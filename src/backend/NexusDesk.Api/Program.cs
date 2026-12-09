using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using NexusDesk.Api.HealthChecks;
using NexusDesk.Audit.Infrastructure;
using NexusDesk.Audit.Infrastructure.Endpoints;
using NexusDesk.Billing.Infrastructure;
using NexusDesk.Billing.Infrastructure.Endpoints;
using NexusDesk.Catalog.Infrastructure;
using NexusDesk.Catalog.Infrastructure.Endpoints;
using NexusDesk.Crm.Infrastructure;
using NexusDesk.Crm.Infrastructure.Endpoints;
using NexusDesk.Http;
using NexusDesk.Identity.Infrastructure;
using NexusDesk.Identity.Infrastructure.Endpoints;
using Npgsql;

// "dotnet NexusDesk.Api.dll migrate": apply the database migrations as the owner and exit. Production runs this as a
// separate deployment step (deploy/compose.yaml), so the API itself never needs the owner's password.
var migrateOnly = args.Contains("migrate", StringComparer.Ordinal);

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    // Structured JSON logs outside development, ready for any log collector.
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole();
}

// RFC 9457 Problem Details for every error response (exceptions, 4xx/5xx without body).
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

// Numbers are numbers: don't also accept "123" in JSON bodies (keeps the OpenAPI types exact: number, not number | string).
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

// One pooled data source for the whole app. Resolved lazily so tests can supply the connection string.
// It logs in as the restricted role nexusdesk_app (row-level security applies); migrations use PostgresMigrations.
builder.Services.AddSingleton(sp =>
{
    var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("Postgres")
        ?? throw new InvalidOperationException(
            "Connection string 'Postgres' is missing. See README (user-secrets) or set ConnectionStrings__Postgres.");
    return NpgsqlDataSource.Create(connectionString);
});

builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres", tags: [HealthTags.Ready]);

// Behind the reverse proxy (Caddy, see deploy/): trust its X-Forwarded-For/-Proto headers, so rate limits see the real
// client IP and the app knows the request arrived over HTTPS. Only proxies in ForwardedHeaders:KnownNetworks
// (plus localhost) are trusted; anyone else could fake these headers.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

// The keys that sign session and anti-forgery cookies. Kept in memory they vanish with the container, logging
// everyone out on every update; DataProtection:KeysPath stores them on a volume instead (deploy/compose.yaml).
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection()
        .SetApplicationName("NexusDesk")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// CSRF protection for the cookie session (see AntiforgeryTokens).
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AntiforgeryTokens.HeaderName;
    options.Cookie.Name = AntiforgeryTokens.InternalCookieName;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// Rate limits (429 + Retry-After when exceeded):
// - every API request: per signed-in user, otherwise per client IP – stops scripts from hammering the API;
// - login/registration: per client IP – brute-force protection;
// - PDF/XRechnung: per user – rendering a document costs far more than a normal request.
// Behind a reverse proxy the IP needs forwarded headers (deployment phase), otherwise all clients share one IP.
var apiPermitsPerMinute = builder.Configuration.GetValue("RateLimiting:ApiPermitsPerMinute", 300);
var authPermitsPerMinute = builder.Configuration.GetValue("RateLimiting:AuthenticationPermitsPerMinute", 10);
var documentPermitsPerMinute = builder.Configuration.GetValue("RateLimiting:DocumentPermitsPerMinute", 30);
builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        httpContext.Request.Path.StartsWithSegments("/api")
            ? PerMinute(ClientKey(httpContext), apiPermitsPerMinute)
            : RateLimitPartition.GetNoLimiter(string.Empty));
    options.AddPolicy(RateLimitPolicies.Authentication, httpContext =>
        PerMinute(httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", authPermitsPerMinute));
    options.AddPolicy(RateLimitPolicies.Documents, httpContext => PerMinute(ClientKey(httpContext), documentPermitsPerMinute));

    options.OnRejected = async (context, cancellationToken) =>
    {
        var response = context.HttpContext.Response;
        response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails =
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Too many requests.",
                Detail = "Please wait a moment and try again.",
                Extensions = { ["code"] = "RateLimit.Exceeded" },
            },
        });
    };
});

// ---- Modules ----
builder.Services.AddIdentityModule(builder.Environment);
builder.Services.AddAuditModule();
builder.Services.AddCrmModule();
builder.Services.AddCatalogModule();
builder.Services.AddBillingModule();

var app = builder.Build();

// Production applies migrations as a deployment step ("migrate", see above); on startup only in dev/test.
// Migrations change tables, which the API's own login (nexusdesk_app) may not: they run as the database owner.
if (migrateOnly || app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    var owner = app.Configuration.GetConnectionString("PostgresMigrations")
        ?? throw new InvalidOperationException(
            "Connection string 'PostgresMigrations' (the database owner) is missing. See README (user-secrets).");
    await app.Services.MigrateIdentityDatabaseAsync(owner);
    await app.Services.MigrateAuditDatabaseAsync(owner);
    await app.Services.MigrateCrmDatabaseAsync(owner);
    await app.Services.MigrateCatalogDatabaseAsync(owner);
    await app.Services.MigrateBillingDatabaseAsync(owner);
    app.Logger.LogInformation("Database migrations applied.");
}

if (migrateOnly)
{
    return;
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous(); // /openapi/v1.json
}

// Liveness: the process is up. Never depends on external systems, so orchestrators don't restart on DB hiccups.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();

// Readiness: the app can serve traffic (database reachable).
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(HealthTags.Ready) })
    .AllowAnonymous();

// Versioned API. Every state-changing request must carry the anti-forgery token.
var api = app.MapGroup("/api/v1").AddEndpointFilter<ValidateAntiforgeryFilter>();
api.MapIdentityEndpoints();
api.MapCrmEndpoints();
api.MapCatalogEndpoints();
api.MapBillingEndpoints();
api.MapAuditEndpoints();

await app.RunAsync();

static RateLimitPartition<string> PerMinute(string key, int permits) =>
    RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = permits,
        Window = TimeSpan.FromMinutes(1),
    });

static string ClientKey(HttpContext httpContext) =>
    httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId
        ? "user:" + userId
        : "ip:" + (httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");
