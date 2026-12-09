using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

public sealed class AuthEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Register_CreatesOrganizationWithOwner_AndSignsIn()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        var (email, _, registered) = await client.RegisterAsync("Müller & Söhne GmbH", Ct);
        var me = await client.Http.GetFromJsonAsync<MeDto>("/api/v1/auth/me", Ct);

        Assert.Equal(registered, me);
        Assert.Equal(email, me!.Email);
        Assert.Equal("Owner", me.Role);
        Assert.Equal("Müller & Söhne GmbH", me.Tenant.Name);
        Assert.StartsWith("mueller-soehne-gmbh", me.Tenant.Slug, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SessionCookie_IsHttpOnlyAndSameSiteStrict()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await client.PostAsync("/api/v1/auth/register", new
        {
            organizationName = "Cookie Check",
            displayName = "Test",
            email = $"{Guid.NewGuid():N}@example.com",
            password = "correct horse battery staple",
        }, Ct);

        var sessionCookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("nexusdesk.session=", StringComparison.Ordinal));
        Assert.Contains("httponly", sessionCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", sessionCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Register_WithTakenEmail_Returns409_AndLeavesNoOrphanOrganization()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (email, _, _) = await client.RegisterAsync("First Org", Ct);
        var orphanName = $"Orphan {Guid.NewGuid():N}";

        using var response = await client.PostAsync("/api/v1/auth/register", new
        {
            organizationName = orphanName,
            displayName = "Someone Else",
            email = email.ToUpperInvariant(), // emails are case-insensitive
            password = "another long passphrase",
        }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Identity.Email.Taken");
        var orphans = await postgres.ScalarAsync<long>("SELECT count(*) FROM identity.tenants WHERE name = @name", ("name", orphanName));
        Assert.Equal(0, orphans);
    }

    [Fact]
    public async Task Register_WithShortPassword_Returns400()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await client.PostAsync("/api/v1/auth/register", new
        {
            organizationName = "Short Password Inc",
            displayName = "Test",
            email = $"{Guid.NewGuid():N}@example.com",
            password = "short",
        }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Identity.Password.Rejected");
    }

    [Fact]
    public async Task Register_WithInvalidEmail_Returns400()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await client.PostAsync("/api/v1/auth/register", new
        {
            organizationName = "Org",
            displayName = "Test",
            email = "not-an-email",
            password = "correct horse battery staple",
        }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Identity.Email.Invalid");
    }

    [Fact]
    public async Task Login_WithCorrectCredentials_StartsSession()
    {
        using var registrar = await ApiClient.CreateAsync(_factory, Ct);
        var (email, password, registered) = await registrar.RegisterAsync("Login Org", Ct);
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await client.PostAsync("/api/v1/auth/login", new { email, password }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(registered, await response.Content.ReadFromJsonAsync<MeDto>(Ct));
        Assert.Equal(HttpStatusCode.OK, (await client.Http.GetAsync("/api/v1/auth/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPasswordOrUnknownEmail_ReturnsTheSameError()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (email, _, _) = await client.RegisterAsync("Enumeration Org", Ct);
        await client.PostAsync("/api/v1/auth/logout", null, Ct);

        using var wrongPassword = await client.PostAsync("/api/v1/auth/login", new { email, password = "wrong password!!" }, Ct);
        using var unknownEmail = await client.PostAsync("/api/v1/auth/login", new { email = "nobody@example.com", password = "wrong password!!" }, Ct);

        await AssertProblemAsync(wrongPassword, HttpStatusCode.Unauthorized, "Identity.Credentials.Invalid");
        await AssertProblemAsync(unknownEmail, HttpStatusCode.Unauthorized, "Identity.Credentials.Invalid");
    }

    [Fact]
    public async Task Login_AfterFiveFailures_LocksTheAccount_EvenForTheCorrectPassword()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (email, password, _) = await client.RegisterAsync("Lockout Org", Ct);
        await client.PostAsync("/api/v1/auth/logout", null, Ct);

        for (var i = 0; i < 5; i++)
        {
            using var _ = await client.PostAsync("/api/v1/auth/login", new { email, password = "wrong password!!" }, Ct);
        }

        using var response = await client.PostAsync("/api/v1/auth/login", new { email, password }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Identity.Account.LockedOut");
    }

    [Fact]
    public async Task Logout_EndsTheSession()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Logout Org", Ct);

        using var logout = await client.PostAsync("/api/v1/auth/logout", null, Ct);
        using var me = await client.Http.GetAsync("/api/v1/auth/me", Ct);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Me_WhenAnonymous_Returns401ProblemDetails()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await client.Http.GetAsync("/api/v1/auth/me", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task StateChangingRequest_WithoutAntiforgeryToken_IsRejected()
    {
        using var plainClient = _factory.CreateClient(); // no XSRF header handling

        using var response = await plainClient.PostAsJsonAsync("/api/v1/auth/login", new { email = "a@b.de", password = "x" }, Ct);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Http.Antiforgery");
    }

    [Fact]
    public async Task AntiforgeryToken_IsRotatedOnSignIn()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var anonymousToken = client.Cookie("XSRF-TOKEN");

        await client.RegisterAsync("Rotation Org", Ct);

        Assert.NotNull(anonymousToken);
        Assert.NotEqual(anonymousToken, client.Cookie("XSRF-TOKEN"));
        // The rotated token is valid for the signed-in user.
        using var logout = await client.PostAsync("/api/v1/auth/logout", null, Ct);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }

    internal static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>(Ct);
        Assert.Equal(code, problem!.Code);
    }
}
