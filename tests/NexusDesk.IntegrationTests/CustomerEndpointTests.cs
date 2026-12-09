using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>The CRM API end to end: HTTP → handlers → EF Core → PostgreSQL, including concurrency and paging.</summary>
public sealed class CustomerEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private async Task<ApiClient> SignedInAsync()
    {
        var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("CRM Test GmbH", Ct);
        return client;
    }

    private static string Url(Guid id, string suffix = "") => $"/api/v1/customers/{id}{suffix}";

    [Fact]
    public async Task Create_AssignsNumbersPerTenant_AndReturnsLocationAndETag()
    {
        using var client = await SignedInAsync();

        using var response = await client.PostAsync("/api/v1/customers", new
        {
            kind = "Company",
            name = "  Müller & Söhne GmbH ",
            email = "info@mueller.example",
            billingAddress = new { street = "Hauptstr. 1", postalCode = "10115", city = "Berlin", country = "de" },
        }, Ct);
        var second = await client.CreateCustomerAsync("Second", Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var customer = (await response.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        Assert.Equal($"/api/v1/customers/{customer.Id}", response.Headers.Location!.OriginalString);
        Assert.Equal(customer.ETag, response.Headers.ETag!.ToString());
        Assert.Equal("C-00001", customer.Number); // every tenant starts at 1
        Assert.Equal("C-00002", second.Number);
        Assert.Equal("Müller & Söhne GmbH", customer.Name);
        Assert.Equal(new AddressDto("Hauptstr. 1", "10115", "Berlin", "DE"), customer.BillingAddress);
        Assert.Equal("Active", customer.Status);
        Assert.Equal("de", customer.Language); // invoices in German unless chosen otherwise
    }

    [Fact]
    public async Task ConcurrentCreates_GetDistinctNumbers()
    {
        using var client = await SignedInAsync();

        var customers = await Task.WhenAll(Enumerable.Range(1, 10).Select(i => client.CreateCustomerAsync($"Parallel {i}", Ct)));

        Assert.Equal(10, customers.Select(c => c.Number).Distinct().Count());
    }

    [Fact]
    public async Task Create_WithInvalidInput_ReturnsProblemWithCode()
    {
        using var client = await SignedInAsync();

        using var response = await client.PostAsync("/api/v1/customers", new { kind = "Company", name = "Acme", email = "nope" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDto>(Ct);
        Assert.Equal("Crm.Customer.Email.Invalid", problem!.Code);
    }

    [Fact]
    public async Task Get_ReturnsTheCustomerWithItsETag()
    {
        using var client = await SignedInAsync();
        var created = await client.CreateCustomerAsync("Acme", Ct);

        using var response = await client.Http.GetAsync(Url(created.Id), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(created.ETag, response.Headers.ETag!.ToString());
        Assert.Equivalent(created, await response.Content.ReadFromJsonAsync<CustomerDto>(Ct), strict: true);
    }

    [Fact]
    public async Task Get_UnknownCustomer_Returns404()
    {
        using var client = await SignedInAsync();

        using var response = await client.Http.GetAsync(Url(Guid.NewGuid()), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithoutIfMatch_Returns428()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);

        using var response = await client.SendAsync(HttpMethod.Put, Url(customer.Id), new { kind = "Company", name = "New" }, null, Ct);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
    }

    [Fact]
    public async Task Update_WithCurrentVersion_SavesAndReturnsANewVersion()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);

        using var response = await client.SendAsync(HttpMethod.Put, Url(customer.Id), new { kind = "Person", name = "Ada Lovelace" }, customer.ETag, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        Assert.Equal("Ada Lovelace", updated.Name);
        Assert.Equal("Person", updated.Kind);
        Assert.NotEqual(customer.Version, updated.Version);
        Assert.Equal(updated.ETag, response.Headers.ETag!.ToString());
    }

    [Fact]
    public async Task LostUpdates_ArePrevented()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);

        // Two people opened the same version; the first one saves.
        using var first = await client.SendAsync(HttpMethod.Put, Url(customer.Id), new { kind = "Company", name = "First" }, customer.ETag, Ct);
        using var second = await client.SendAsync(HttpMethod.Put, Url(customer.Id), new { kind = "Company", name = "Second" }, customer.ETag, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, second.StatusCode);
        Assert.Equal("Crm.Customer.Modified", (await second.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
        var stored = await client.Http.GetFromJsonAsync<CustomerDto>(Url(customer.Id), Ct);
        Assert.Equal("First", stored!.Name);
    }

    [Fact]
    public async Task ContactChanges_ChangeTheCustomerVersion()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);

        using var added = await client.PostAsync(Url(customer.Id, "/contacts"), new { firstName = "Jane", lastName = "Doe", isPrimary = true }, Ct);
        using var staleEdit = await client.SendAsync(HttpMethod.Put, Url(customer.Id), new { kind = "Company", name = "X" }, customer.ETag, Ct);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleEdit.StatusCode);
    }

    [Fact]
    public async Task SwitchingThePrimaryContact_KeepsExactlyOnePrimary()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);
        using var first = await client.PostAsync(Url(customer.Id, "/contacts"), new { lastName = "First", isPrimary = true }, Ct);
        var withFirst = (await first.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;

        using var second = await client.PostAsync(Url(customer.Id, "/contacts"), new { lastName = "Second", isPrimary = true }, Ct);
        var withBoth = (await second.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;

        Assert.Equal("Second", Assert.Single(withBoth.Contacts, c => c.IsPrimary).LastName);
        Assert.Equal(1L, await postgres.ScalarAsync<long>(
            "SELECT count(*) FROM crm.contacts WHERE customer_id = @id AND is_primary", ("id", customer.Id)));

        // Make the first one primary again via update.
        var firstId = withFirst.Contacts.Single().Id;
        using var updated = await client.SendAsync(HttpMethod.Put, Url(customer.Id, $"/contacts/{firstId}"), new { lastName = "First", isPrimary = true }, null, Ct);
        var final = (await updated.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        Assert.Equal(firstId, Assert.Single(final.Contacts, c => c.IsPrimary).Id);
    }

    [Fact]
    public async Task RemoveContact_RemovesIt()
    {
        using var client = await SignedInAsync();
        var customer = await client.CreateCustomerAsync("Acme", Ct);
        using var added = await client.PostAsync(Url(customer.Id, "/contacts"), new { lastName = "Doe" }, Ct);
        var contactId = (await added.Content.ReadFromJsonAsync<CustomerDto>(Ct))!.Contacts.Single().Id;

        using var removed = await client.SendAsync(HttpMethod.Delete, Url(customer.Id, $"/contacts/{contactId}"), null, null, Ct);

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Empty((await removed.Content.ReadFromJsonAsync<CustomerDto>(Ct))!.Contacts);
    }

    [Fact]
    public async Task ArchivedCustomers_AreHiddenByDefault_AndReadOnly()
    {
        using var client = await SignedInAsync();
        var active = await client.CreateCustomerAsync("Active One", Ct);
        var archived = await client.CreateCustomerAsync("Archived One", Ct);

        using var archive = await client.PostAsync(Url(archived.Id, "/archive"), null, Ct);
        using var edit = await client.PostAsync(Url(archived.Id, "/contacts"), new { lastName = "Doe" }, Ct);
        var defaultList = await client.Http.GetFromJsonAsync<CustomerPageDto>("/api/v1/customers", Ct);
        var archivedList = await client.Http.GetFromJsonAsync<CustomerPageDto>("/api/v1/customers?status=archived", Ct);
        var allList = await client.Http.GetFromJsonAsync<CustomerPageDto>("/api/v1/customers?status=all", Ct);

        Assert.Equal(HttpStatusCode.OK, archive.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal([active.Id], defaultList!.Items.Select(c => c.Id));
        Assert.Equal([archived.Id], archivedList!.Items.Select(c => c.Id));
        Assert.Equal(2, allList!.Items.Count);

        using var reactivate = await client.PostAsync(Url(archived.Id, "/reactivate"), null, Ct);
        Assert.Equal("Active", (await reactivate.Content.ReadFromJsonAsync<CustomerDto>(Ct))!.Status);
    }

    [Fact]
    public async Task List_PagesThroughAllCustomersInNameOrder()
    {
        using var client = await SignedInAsync();
        string[] names = ["delta", "Alpha", "charlie", "Echo", "bravo", "Alpha", "foxtrot"];
        foreach (var name in names)
        {
            await client.CreateCustomerAsync(name, Ct);
        }

        var seen = new List<CustomerSummaryDto>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = "/api/v1/customers?limit=3" + (cursor is null ? "" : $"&cursor={cursor}");
            var page = (await client.Http.GetFromJsonAsync<CustomerPageDto>(url, Ct))!;
            seen.AddRange(page.Items);
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null);

        Assert.Equal(3, pages);
        Assert.Equal(7, seen.Select(c => c.Id).Distinct().Count());
        Assert.Equal(["Alpha", "Alpha", "bravo", "charlie", "delta", "Echo", "foxtrot"], seen.Select(c => c.Name));
    }

    [Fact]
    public async Task Search_MatchesNameNumberAndCity_CaseInsensitive()
    {
        using var client = await SignedInAsync();
        var mueller = await client.CreateCustomerAsync("Müller GmbH", Ct, city: "Hamburg");
        var percent = await client.CreateCustomerAsync("100% Solutions", Ct);
        await client.CreateCustomerAsync("Other AG", Ct, city: "Berlin");

        async Task<IEnumerable<Guid>> SearchAsync(string term) =>
            (await client.Http.GetFromJsonAsync<CustomerPageDto>($"/api/v1/customers?search={Uri.EscapeDataString(term)}", Ct))!.Items.Select(c => c.Id);

        Assert.Equal([mueller.Id], await SearchAsync("MÜLL"));
        Assert.Equal([mueller.Id], await SearchAsync("hamb"));
        Assert.Equal([mueller.Id], await SearchAsync(mueller.Number));
        Assert.Equal([percent.Id], await SearchAsync("%")); // LIKE wildcards are matched literally
    }

    [Theory]
    [InlineData("?status=deleted")]
    [InlineData("?cursor=not-a-cursor")]
    public async Task List_RejectsInvalidParameters(string query)
    {
        using var client = await SignedInAsync();

        using var response = await client.Http.GetAsync("/api/v1/customers" + query, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Customers_RequireASession()
    {
        using var anonymous = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await anonymous.Http.GetAsync("/api/v1/customers", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
