using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>
/// The most important guarantee of a multi-tenant SaaS: one organization never sees another's data.
/// Every module with tenant data gets a test like this.
/// </summary>
public sealed class TenantIsolationTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task EachTenant_SeesOnlyItsOwnMembers()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        var (_, _, aliceMe) = await alice.RegisterAsync("Alice Corp", Ct);
        var (_, _, bobMe) = await bob.RegisterAsync("Bob Corp", Ct);

        var aliceMembers = await alice.Http.GetFromJsonAsync<List<MemberDto>>("/api/v1/tenant/members", Ct);
        var bobMembers = await bob.Http.GetFromJsonAsync<List<MemberDto>>("/api/v1/tenant/members", Ct);

        Assert.Equal(aliceMe.UserId, Assert.Single(aliceMembers!).UserId);
        Assert.Equal(bobMe.UserId, Assert.Single(bobMembers!).UserId);
    }

    [Fact]
    public async Task EachSession_IsBoundToItsOwnTenant()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        var (_, _, aliceRegistered) = await alice.RegisterAsync("Alice GmbH", Ct);
        var (_, _, bobRegistered) = await bob.RegisterAsync("Bob GmbH", Ct);

        var aliceMe = await alice.Http.GetFromJsonAsync<MeDto>("/api/v1/auth/me", Ct);
        var bobMe = await bob.Http.GetFromJsonAsync<MeDto>("/api/v1/auth/me", Ct);

        Assert.Equal(aliceRegistered.Tenant.Id, aliceMe!.Tenant.Id);
        Assert.Equal(bobRegistered.Tenant.Id, bobMe!.Tenant.Id);
        Assert.NotEqual(aliceMe.Tenant.Id, bobMe.Tenant.Id);
    }

    [Fact]
    public async Task TenantData_RequiresASession()
    {
        using var anonymous = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await anonymous.Http.GetAsync("/api/v1/tenant/members", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customers_OfAnotherTenant_AreInvisibleAndUntouchable()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        await alice.RegisterAsync("Alice Customers", Ct);
        await bob.RegisterAsync("Bob Customers", Ct);
        var secret = await alice.CreateCustomerAsync("Alice's Secret Customer", Ct);
        var url = $"/api/v1/customers/{secret.Id}";

        var bobList = await bob.Http.GetFromJsonAsync<CustomerPageDto>("/api/v1/customers?status=all", Ct);
        using var get = await bob.Http.GetAsync(url, Ct);
        using var put = await bob.SendAsync(HttpMethod.Put, url, new { kind = "Company", name = "Hacked" }, secret.ETag, Ct);
        using var archive = await bob.PostAsync($"{url}/archive", null, Ct);
        using var contact = await bob.PostAsync($"{url}/contacts", new { lastName = "Intruder" }, Ct);
        var bobsOwn = await bob.CreateCustomerAsync("Bob's First", Ct);

        Assert.Empty(bobList!.Items);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, contact.StatusCode);
        Assert.Equal("C-00001", bobsOwn.Number); // numbering is per tenant too

        var stillSecret = await alice.Http.GetFromJsonAsync<CustomerDto>(url, Ct);
        Assert.Equal("Alice's Secret Customer", stillSecret!.Name);
        Assert.Equal("Active", stillSecret.Status);
        Assert.Empty(stillSecret.Contacts);
    }

    [Fact]
    public async Task Products_OfAnotherTenant_AreInvisibleAndUntouchable()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        await alice.RegisterAsync("Alice Products", Ct);
        await bob.RegisterAsync("Bob Products", Ct);
        var secret = await alice.CreateProductAsync("SECRET-1", "Alice's Secret Product", Ct);
        var url = $"/api/v1/products/{secret.Id}";

        var bobList = await bob.Http.GetFromJsonAsync<ProductPageDto>("/api/v1/products?status=all", Ct);
        using var get = await bob.Http.GetAsync(url, Ct);
        using var put = await bob.SendAsync(HttpMethod.Put, url,
            new { sku = "SECRET-1", name = "Hacked", unit = "H87", unitPrice = 0m, currency = "EUR", taxRate = 0m }, secret.ETag, Ct);
        using var archive = await bob.PostAsync($"{url}/archive", null, Ct);
        var bobsOwn = await bob.CreateProductAsync("SECRET-1", "Bob's product with the same SKU", Ct);

        Assert.Empty(bobList!.Items);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, put.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, archive.StatusCode);
        Assert.Equal("SECRET-1", bobsOwn.Sku); // SKUs are unique per tenant, not globally

        var stillSecret = await alice.Http.GetFromJsonAsync<ProductDto>(url, Ct);
        Assert.Equal("Alice's Secret Product", stillSecret!.Name);
        Assert.Equal("Active", stillSecret.Status);
    }

    [Fact]
    public async Task Invoices_OfAnotherTenant_AreInvisibleAndUntouchable_AndNumberedSeparately()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        await alice.RegisterAsync("Alice Invoices", Ct);
        await bob.RegisterAsync("Bob Invoices", Ct);
        await alice.CompleteCompanyAsync(Ct);
        await bob.CompleteCompanyAsync(Ct);
        var aliceCustomer = await alice.CreateBillableCustomerAsync("Alice's Customer", Ct);
        var draft = await alice.CreateIssuableDraftAsync(aliceCustomer.Id, Ct);
        var secret = await alice.InvoiceAsync(HttpMethod.Post, $"/api/v1/invoices/{draft.Id}/issue", null, draft.ETag, Ct);
        var url = $"/api/v1/invoices/{secret.Id}";

        var bobList = await bob.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices", Ct);
        using var get = await bob.Http.GetAsync(url, Ct);
        using var pay = await bob.PostAsync($"{url}/payments", new { amount = 1m, paidOn = "2026-01-01", method = "Cash" }, Ct);
        using var cancel = await bob.PostAsync($"{url}/cancel", null, Ct);
        using var invoiceAlicesCustomer = await bob.PostAsync("/api/v1/invoices", new { customerId = aliceCustomer.Id }, Ct);
        var bobCustomer = await bob.CreateBillableCustomerAsync("Bob's Customer", Ct);
        var bobDraft = await bob.CreateIssuableDraftAsync(bobCustomer.Id, Ct);
        var bobsFirst = await bob.InvoiceAsync(HttpMethod.Post, $"/api/v1/invoices/{bobDraft.Id}/issue", null, bobDraft.ETag, Ct);

        Assert.Empty(bobList!.Items);
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, pay.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invoiceAlicesCustomer.StatusCode); // CRM's contract doesn't find it either
        Assert.Equal(secret.Number, bobsFirst.Number); // numbering is per tenant

        var stillSecret = await alice.Http.GetFromJsonAsync<InvoiceDto>(url, Ct);
        Assert.Equal(("Issued", 0m), (stillSecret!.Status, stillSecret.AmountPaid));
    }
}
