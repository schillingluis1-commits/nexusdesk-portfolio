using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NexusDesk.Http;
using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.Identity.Infrastructure.Accounts;
using NexusDesk.Identity.Infrastructure.Auth;
using NexusDesk.Identity.Infrastructure.Endpoints;
using NexusDesk.Identity.Infrastructure.Persistence;
using NexusDesk.SharedKernel.Application;
using NexusDesk.Persistence;
using Npgsql;

namespace NexusDesk.Identity.Infrastructure;

/// <summary>Registers the Identity module: persistence, accounts, cookie sessions and the authorization defaults.</summary>
public static class IdentityModule
{
    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        services.AddNexusPersistence();
        services.AddDbContext<IdentityModuleDbContext>((sp, options) =>
        {
            ConfigureDbContext(options, sp.GetRequiredService<NpgsqlDataSource>());
            options.UseNexusInterceptors(sp); // tenant for row-level security + audit log
        });

        // ---- Accounts (ASP.NET Core Identity, users only: roles are per tenant) ----
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Length over composition rules (NIST SP 800-63B): long passphrases beat "P@ssw0rd1".
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<IdentityModuleDbContext>()
            .AddSignInManager();

        // ---- Cookie session ----
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "nexusdesk.session";
            options.Cookie.HttpOnly = true;                     // invisible to JavaScript (XSS can't steal it)
            options.Cookie.SameSite = SameSiteMode.Strict;      // never sent on cross-site requests
            options.Cookie.SecurePolicy = environment.IsDevelopment() || environment.IsEnvironment("Testing")
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;

            // An API answers with status codes instead of redirecting to a login page.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });
        services.Configure<SecurityStampValidatorOptions>(options =>
            options.OnRefreshingPrincipal = SessionManager.KeepTenantClaims);

        // Secure by default: every endpoint requires a signed-in user with a tenant unless it opts out.
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireClaim(NexusClaimTypes.TenantId)
                .Build())
            // Organization-wide settings (company details) and the audit log: owners and admins. Members get 403.
            .AddPolicy(AuthorizationPolicies.ManageOrganization, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(NexusClaimTypes.TenantId)
                .RequireRole(nameof(TenantRole.Owner), nameof(TenantRole.Admin)));

        // ---- Module services ----
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IUserAccounts, UserAccounts>();
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IIdentityUnitOfWork, IdentityUnitOfWork>();
        services.AddScoped<RegisterTenantHandler>();
        services.AddScoped<LoginHandler>();
        services.AddScoped<SessionManager>();
        services.AddScoped<IdentityQueries>();
        services.AddScoped<UpdateCompanyHandler>();
        services.AddScoped<Contracts.ICompanyDirectory, CompanyDirectory>();

        return services;
    }

    /// <summary>Applies pending migrations of the Identity schema, as the database owner.</summary>
    public static Task MigrateIdentityDatabaseAsync(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default) =>
        services.MigrateAsync<IdentityModuleDbContext>(ownerConnectionString, cancellationToken);

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", IdentityModuleDbContext.Schema))
            .UseSnakeCaseNamingConvention();

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", IdentityModuleDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
