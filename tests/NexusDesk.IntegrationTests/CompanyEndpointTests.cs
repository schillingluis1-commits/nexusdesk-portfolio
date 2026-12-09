using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>The organization's company details (Identity module): read, update with If-Match, validation.</summary>
public sealed class CompanyEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task NewOrganization_HasOnlyItsName_AndTheDefaultCurrency()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Fresh GmbH", Ct);

        using var response = await client.Http.GetAsync("/api/v1/tenant/company", Ct);
        var company = (await response.Content.ReadFromJsonAsync<CompanyDto>(Ct))!;

        Assert.Equal(company.ETag, response.Headers.ETag!.ToString());
        Assert.Equal("Fresh GmbH", company.Name);
        Assert.Equal("EUR", company.DefaultCurrency);
        Assert.Null(company.Street);
        Assert.Null(company.VatId);
    }

    [Fact]
    public async Task Update_SavesNormalizedDetails_AndRenamesTheOrganization()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Old Name GmbH", Ct);

        var company = await client.CompleteCompanyAsync(Ct, name: "New Name GmbH");
        var me = await client.Http.GetFromJsonAsync<MeDto>("/api/v1/auth/me", Ct);

        Assert.Equal("New Name GmbH", company.Name);
        Assert.Equal("DE89370400440532013000", company.Iban);
        Assert.Equal("New Name GmbH", me!.Tenant.Name);
    }

    [Fact]
    public async Task Update_RequiresIfMatch_AndRefusesOutdatedVersions()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Versioned GmbH", Ct);
        var original = (await client.Http.GetFromJsonAsync<CompanyDto>("/api/v1/tenant/company", Ct))!;
        await client.CompleteCompanyAsync(Ct);

        using var missing = await client.SendAsync(HttpMethod.Put, "/api/v1/tenant/company", new { name = "X" }, null, Ct);
        using var stale = await client.SendAsync(HttpMethod.Put, "/api/v1/tenant/company", new { name = "X" }, original.ETag, Ct);

        Assert.Equal(HttpStatusCode.PreconditionRequired, missing.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("Identity.Tenant.Modified", (await stale.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Theory]
    [InlineData("DE89370400440532013001", null, "Identity.Company.Iban.Invalid")]
    [InlineData(null, "Germany", "Identity.Company.Country.Invalid")]
    public async Task Update_WithInvalidDetails_ReturnsProblemWithCode(string? iban, string? country, string code)
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Invalid GmbH", Ct);
        var company = (await client.Http.GetFromJsonAsync<CompanyDto>("/api/v1/tenant/company", Ct))!;

        using var response = await client.SendAsync(HttpMethod.Put, "/api/v1/tenant/company", new { name = "Invalid GmbH", iban, country }, company.ETag, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }
}
