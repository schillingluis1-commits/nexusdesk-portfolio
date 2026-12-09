using System.Net;
using System.Net.Http.Json;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>The audit log records who changed what, in the same transaction as the change, per organization.</summary>
public sealed class AuditLogTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task CustomerChanges_AreRecordedWithUserAndFields_NewestFirst()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (email, _, _) = await client.RegisterAsync("Audit GmbH", Ct);
        var customer = await client.CreateCustomerAsync("Acme", Ct, city: "Berlin");

        using (var update = await client.SendAsync(HttpMethod.Put, $"/api/v1/customers/{customer.Id}",
            new { kind = "Company", name = "Acme GmbH", billingAddress = new { city = "Hamburg" } }, customer.ETag, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        }

        using (var contact = await client.PostAsync($"/api/v1/customers/{customer.Id}/contacts", new { lastName = "Doe" }, Ct))
        {
            Assert.True(contact.IsSuccessStatusCode);
        }

        var log = await HistoryAsync(client, "Customer", customer.Id);

        Assert.Collection(log.Items,
            contactAdded =>
            {
                Assert.Equal(("Contact", "Created"), (contactAdded.Part, contactAdded.Action));
                Assert.Contains(contactAdded.Changes, c => c is { Field: "lastName", Old: null, New: "Doe" });
            },
            updated =>
            {
                Assert.Equal((null, "Updated"), (updated.Part, updated.Action));
                Assert.Contains(updated.Changes, c => c is { Field: "name", Old: "Acme", New: "Acme GmbH" });
                Assert.Contains(updated.Changes, c => c is { Field: "billingAddress.city", Old: "Berlin", New: "Hamburg" });
                Assert.Equal($"{customer.Number} Acme GmbH", updated.EntityLabel);
            },
            created =>
            {
                Assert.Equal("Created", created.Action);
                Assert.Contains(created.Changes, c => c is { Field: "number" } && c.New == customer.Number);
            });
        Assert.All(log.Items, entry => Assert.Equal(email, entry.UserName));
        Assert.All(log.Items, entry => Assert.DoesNotContain(entry.Changes, c => c.Field is "id" or "tenantId" or "version"));
    }

    [Fact]
    public async Task InvoiceLifecycle_IsRecorded_IncludingStoredDocuments()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Audit Billing GmbH", Ct);
        await client.CompleteCompanyAsync(Ct);
        var customer = await client.CreateBillableCustomerAsync("Kunde AG", Ct);
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);
        var issued = await client.InvoiceAsync(HttpMethod.Post, $"/api/v1/invoices/{draft.Id}/issue", null, draft.ETag, Ct);
        using (var pdf = await client.Http.GetAsync($"/api/v1/invoices/{draft.Id}/pdf", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        }

        var log = await HistoryAsync(client, "Invoice", draft.Id);

        var document = log.Items[0];
        Assert.Equal(("Document", "Created"), (document.Part, document.Action));
        Assert.Contains(document.Changes, c => c is { Field: "kind", New: "pdf" });
        Assert.Contains(document.Changes, c => c.Field == "sha256" && c.New!.Length == 64);
        Assert.DoesNotContain(document.Changes, c => c.Field == "content");

        var issuing = log.Items[1];
        Assert.Contains(issuing.Changes, c => c is { Field: "status", Old: "Draft", New: "Issued" });
        Assert.Contains(issuing.Changes, c => c.Field == "number" && c.Old == null && c.New == issued.Number);
        Assert.Equal(issued.Number, issuing.EntityLabel);
        Assert.Contains(log.Items, e => e is { Part: "Line", Action: "Created" });
    }

    [Fact]
    public async Task DeletedDraft_LeavesItsHistory()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Audit Delete GmbH", Ct);
        var customer = await client.CreateBillableCustomerAsync("Kunde AG", Ct);
        var draft = await client.CreateDraftAsync(customer.Id, Ct);

        using (var delete = await client.SendAsync(HttpMethod.Delete, $"/api/v1/invoices/{draft.Id}", null, draft.ETag, Ct))
        {
            Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        }

        var log = await HistoryAsync(client, "Invoice", draft.Id);
        Assert.Equal(["Deleted", "Created"], log.Items.Select(e => e.Action));
        Assert.Equal("Draft", log.Items[0].EntityLabel);
    }

    [Fact]
    public async Task FailedChange_LeavesNoEntry()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Audit Conflict GmbH", Ct);
        var product = await client.CreateProductAsync("SKU-1", "Widget", Ct);
        var body = new { sku = "SKU-1", name = "Widget 2", unit = "H87", unitPrice = 10m, currency = "EUR", taxRate = 19m };
        using (var first = await client.SendAsync(HttpMethod.Put, $"/api/v1/products/{product.Id}", body, product.ETag, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        }

        // Same, outdated version again: 412, nothing saved, so nothing logged.
        using (var stale = await client.SendAsync(HttpMethod.Put, $"/api/v1/products/{product.Id}", body with { name = "Widget 3" }, product.ETag, Ct))
        {
            Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        }

        var log = await HistoryAsync(client, "Product", product.Id);
        Assert.Equal(["Updated", "Created"], log.Items.Select(e => e.Action));
    }

    [Fact]
    public async Task CompanySettings_AreRecorded_InTheOrganizationLog()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (_, _, me) = await client.RegisterAsync("Audit Settings GmbH", Ct);

        await client.CompleteCompanyAsync(Ct, name: "Settings GmbH");

        var log = (await client.Http.GetFromJsonAsync<AuditLogDto>("/api/v1/audit", Ct))!;
        var entry = Assert.Single(log.Items);
        Assert.Equal(("Company", me.Tenant.Id, "Updated"), (entry.EntityType, entry.EntityId, entry.Action));
        Assert.Contains(entry.Changes, c => c is { Field: "company.city", Old: null, New: "Hamburg" });
        Assert.Contains(entry.Changes, c => c is { Field: "name", Old: "Audit Settings GmbH", New: "Settings GmbH" });
    }

    [Fact]
    public async Task EachOrganization_SeesOnlyItsOwnLog()
    {
        using var alice = await ApiClient.CreateAsync(_factory, Ct);
        using var bob = await ApiClient.CreateAsync(_factory, Ct);
        await alice.RegisterAsync("Alice Audit", Ct);
        await bob.RegisterAsync("Bob Audit", Ct);
        var aliceCustomer = await alice.CreateCustomerAsync("Secret", Ct);

        var bobLog = (await bob.Http.GetFromJsonAsync<AuditLogDto>("/api/v1/audit", Ct))!;
        var bobView = await HistoryAsync(bob, "Customer", aliceCustomer.Id);

        Assert.Empty(bobLog.Items);
        Assert.Empty(bobView.Items);
        Assert.Single((await HistoryAsync(alice, "Customer", aliceCustomer.Id)).Items);
    }

    [Fact]
    public async Task Log_IsPaged_NewestFirst()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Audit Paging GmbH", Ct);
        foreach (var name in new[] { "One", "Two", "Three" })
        {
            await client.CreateCustomerAsync(name, Ct);
        }

        var first = (await client.Http.GetFromJsonAsync<AuditLogDto>("/api/v1/audit?entityType=customer&limit=2", Ct))!;
        var second = (await client.Http.GetFromJsonAsync<AuditLogDto>($"/api/v1/audit?entityType=customer&limit=2&cursor={first.NextCursor}", Ct))!;

        Assert.Equal(["Three", "Two"], first.Items.Select(e => e.EntityLabel![8..]));
        Assert.Equal("One", Assert.Single(second.Items).EntityLabel![8..]);
        Assert.Null(second.NextCursor);
    }

    [Theory]
    [InlineData("/api/v1/audit?entityType=Users", "Audit.EntityType.Invalid")]
    [InlineData("/api/v1/audit?entityId=0193b6a0-0000-7000-8000-000000000000", "Audit.EntityId.TypeRequired")]
    [InlineData("/api/v1/audit?cursor=nonsense", "Audit.Cursor.Invalid")]
    public async Task InvalidFilters_Return400(string url, string code)
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Audit Filter GmbH", Ct);

        using var response = await client.Http.GetAsync(url, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task Log_RequiresASession()
    {
        using var anonymous = await ApiClient.CreateAsync(_factory, Ct);

        using var response = await anonymous.Http.GetAsync("/api/v1/audit", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<AuditLogDto> HistoryAsync(ApiClient client, string entityType, Guid entityId) =>
        (await client.Http.GetFromJsonAsync<AuditLogDto>($"/api/v1/audit?entityType={entityType}&entityId={entityId}", Ct))!;
}
