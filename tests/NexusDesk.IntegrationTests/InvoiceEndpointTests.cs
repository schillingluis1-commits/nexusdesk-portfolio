using System.Net;
using System.Net.Http.Json;
using NexusDesk.Billing.Core.Application;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>
/// The Billing API end to end: drafts, issuing with gap-free numbers, immutability, payments, cancellation.
/// Customers, products and company details come from the other modules through their Contracts.
/// </summary>
public sealed class InvoiceEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private static readonly int Year = BillingCalendar.Today(TimeProvider.System).Year;

    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static string Url(Guid id, string suffix = "") => $"/api/v1/invoices/{id}{suffix}";

    private static string Number(int n) => $"RE-{Year}-{n:D5}";

    /// <summary>A signed-in organization with complete company details and one billable customer.</summary>
    private async Task<(ApiClient Client, CustomerDto Customer)> ReadyToInvoiceAsync()
    {
        var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Billing Test GmbH", Ct);
        await client.CompleteCompanyAsync(Ct);
        return (client, await client.CreateBillableCustomerAsync("Acme GmbH", Ct));
    }

    private static async Task<InvoiceDto> IssueAsync(ApiClient client, InvoiceDto draft) =>
        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct);

    [Fact]
    public async Task Draft_ToIssued_WithProductAndFreeLines()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var product = await client.CreateProductAsync("CONS-1", "Consulting", Ct, unitPrice: 120m, unit: "HUR");

        var draft = await client.CreateDraftAsync(customer.Id, Ct);
        Assert.Equal(("Draft", (string?)null, "EUR", 14), (draft.Status, draft.Number, draft.Currency, draft.PaymentTermDays));
        Assert.Null(draft.Issuer);

        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/lines"), new { productId = product.Id, quantity = 2.5m }, null, Ct);
        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/lines"),
            new { description = "Travel (reduced rate)", quantity = 1m, unit = "LS", unitPrice = 50m, taxRate = 7m }, null, Ct);
        var current = await client.InvoiceAsync(HttpMethod.Get, Url(draft.Id), null, null, Ct);
        var ready = await client.InvoiceAsync(HttpMethod.Put, Url(draft.Id),
            new { customerId = customer.Id, serviceDate = "2026-11-01", serviceEndDate = "2026-11-30", paymentTermDays = 30, notes = "Thank you!" },
            current.ETag, Ct);

        // 2.5 × 120 = 300.00 @ 19 % → 57.00;  50.00 @ 7 % → 3.50
        Assert.Equal([new TaxGroupDto(19m, 300m, 57m), new TaxGroupDto(7m, 50m, 3.5m)], ready.Taxes);
        Assert.Equal((350m, 60.5m, 410.5m), (ready.TotalNet, ready.TotalTax, ready.TotalGross));

        var issued = await IssueAsync(client, ready);

        Assert.Equal("Issued", issued.Status);
        Assert.Equal(Number(1), issued.Number);
        Assert.NotNull(issued.IssueDate);
        Assert.Equal(issued.IssueDate!.Value.AddDays(30), issued.DueDate);
        Assert.Equal(410.5m, issued.AmountDue);
        Assert.Equal(new RecipientDto(customer.Number, "Acme GmbH", null, "Hauptstr. 1", "10115", "Berlin", "DE"), issued.Recipient);
        Assert.Equal(("Demo GmbH", "DE123456789", "DE89370400440532013000"), (issued.Issuer!.Name, issued.Issuer.VatId, issued.Issuer.Iban));
        Assert.Equal(["Consulting", "Travel (reduced rate)"], issued.Lines.Select(l => l.Description));
        Assert.Equal(product.Id, issued.Lines[0].ProductId);
    }

    [Fact]
    public async Task Issue_WithIncompleteCompanyDetails_IsRefused_AndUsesUpNoNumber()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Incomplete GmbH", Ct);
        var customer = await client.CreateBillableCustomerAsync("Acme", Ct);
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);

        using var refused = await client.SendAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("Billing.Invoice.Company.Incomplete", (await refused.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);

        await client.CompleteCompanyAsync(Ct);
        Assert.Equal(Number(1), (await IssueAsync(client, draft)).Number);
    }

    [Fact]
    public async Task ConcurrentIssuing_GivesGapFreeUniqueNumbers()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var drafts = new List<InvoiceDto>();
        for (var i = 0; i < 10; i++)
        {
            drafts.Add(await client.CreateIssuableDraftAsync(customer.Id, Ct));
        }

        var issued = await Task.WhenAll(drafts.Select(d => IssueAsync(client, d)));

        Assert.Equal(Enumerable.Range(1, 10).Select(Number), issued.Select(i => i.Number).Order());
    }

    [Fact]
    public async Task IssuingTheSameDraftTwice_IssuesItOnce()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => client.SendAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct)));
        var next = await IssueAsync(client, await client.CreateIssuableDraftAsync(customer.Id, Ct));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.PreconditionFailed, r.StatusCode));
        Assert.Equal(Number(2), next.Number); // the losers' numbers were given back
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Issue_RequiresIfMatch()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);

        using var response = await client.SendAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, null, Ct);

        Assert.Equal(HttpStatusCode.PreconditionRequired, response.StatusCode);
    }

    [Fact]
    public async Task IssuedInvoices_AreFinal_AndKeepTheirSnapshot()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var issued = await IssueAsync(client, await client.CreateIssuableDraftAsync(customer.Id, Ct));

        using var edit = await client.SendAsync(HttpMethod.Put, Url(issued.Id), new { customerId = customer.Id }, issued.ETag, Ct);
        using var addLine = await client.PostAsync(Url(issued.Id, "/lines"), new { description = "x", quantity = 1m, unit = "H87", unitPrice = 1m, taxRate = 19m }, Ct);
        using var delete = await client.SendAsync(HttpMethod.Delete, Url(issued.Id), null, null, Ct);
        await client.SendAsync(HttpMethod.Put, $"/api/v1/customers/{customer.Id}",
            new { kind = "Company", name = "Renamed AG", billingAddress = new { street = "Neu 1", postalCode = "1", city = "X", country = "AT" } }, customer.ETag, Ct);
        await client.CompleteCompanyAsync(Ct, name: "Renamed Seller GmbH");

        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, addLine.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
        Assert.Equal("Billing.Invoice.NotDraft", (await delete.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
        var stored = await client.Http.GetFromJsonAsync<InvoiceDto>(Url(issued.Id), Ct);
        Assert.Equal("Acme GmbH", stored!.Recipient.Name);
        Assert.Equal("Berlin", stored.Recipient.City);
        Assert.Equal("Demo GmbH", stored.Issuer!.Name);
    }

    [Fact]
    public async Task Payments_MarkTheInvoicePaid_AndCantExceedTheAmountDue()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var issued = await IssueAsync(client, await client.CreateIssuableDraftAsync(customer.Id, Ct));
        var today = issued.IssueDate!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        var partly = await client.InvoiceAsync(HttpMethod.Post, Url(issued.Id, "/payments"),
            new { amount = 100m, paidOn = today, method = "BankTransfer", reference = "SEPA 4711" }, null, Ct);
        using var tooMuch = await client.PostAsync(Url(issued.Id, "/payments"), new { amount = 20m, paidOn = today, method = "Cash" }, Ct);
        var paid = await client.InvoiceAsync(HttpMethod.Post, Url(issued.Id, "/payments"), new { amount = 19m, paidOn = today, method = "Cash" }, null, Ct);

        Assert.Equal(("PartiallyPaid", 19m), (partly.Status, partly.AmountDue));
        Assert.Equal(HttpStatusCode.BadRequest, tooMuch.StatusCode);
        Assert.Equal("Billing.Payment.Amount.TooHigh", (await tooMuch.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
        Assert.Equal(("Paid", 119m, 0m), (paid.Status, paid.AmountPaid, paid.AmountDue));
        Assert.Equal(["BankTransfer", "Cash"], paid.Payments.Select(p => p.Method));
        Assert.Equal("SEPA 4711", paid.Payments[0].Reference);
    }

    [Fact]
    public async Task Cancel_IssuesACancellationInvoice_WithTheNextNumber()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var issued = await IssueAsync(client, await client.CreateIssuableDraftAsync(customer.Id, Ct));

        var cancelled = await client.InvoiceAsync(HttpMethod.Post, Url(issued.Id, "/cancel"), null, null, Ct);
        var cancellation = await client.Http.GetFromJsonAsync<InvoiceDto>(Url(cancelled.CancelledBy!.Id), Ct);
        using var twice = await client.PostAsync(Url(issued.Id, "/cancel"), null, Ct);
        var cancelledList = await client.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices?status=cancelled", Ct);
        var openList = await client.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices?status=open", Ct);

        Assert.Equal(("Cancelled", 0m), (cancelled.Status, cancelled.AmountDue));
        Assert.Equal(Number(2), cancelled.CancelledBy.Number);
        Assert.Equal(("Cancellation", "Issued", Number(2)), (cancellation!.Kind, cancellation.Status, cancellation.Number));
        Assert.Equal(new InvoiceReferenceDto(issued.Id, Number(1)), cancellation.CancelsInvoice);
        Assert.Equal((-100m, -19m, -119m), (cancellation.TotalNet, cancellation.TotalTax, cancellation.TotalGross));
        Assert.Equal(-1m, cancellation.Lines.Single().Quantity);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal(2, cancelledList!.Items.Count);
        Assert.Empty(openList!.Items);
    }

    [Fact]
    public async Task Drafts_CanBeDeleted()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);

        using var deleted = await client.SendAsync(HttpMethod.Delete, Url(draft.Id), null, draft.ETag, Ct);
        using var gone = await client.Http.GetAsync(Url(draft.Id), Ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task DraftLines_CanBeEditedAndRemoved_AndChangeTheVersion()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var draft = await client.CreateIssuableDraftAsync(customer.Id, Ct);
        var line = draft.Lines.Single();

        var edited = await client.InvoiceAsync(HttpMethod.Put, Url(draft.Id, $"/lines/{line.Id}"),
            new { description = "Workshop", quantity = 2m, unit = "DAY", unitPrice = 800m, taxRate = 19m }, draft.ETag, Ct);
        using var stale = await client.SendAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct);
        var removed = await client.InvoiceAsync(HttpMethod.Delete, Url(draft.Id, $"/lines/{line.Id}"), null, edited.ETag, Ct);

        Assert.Equal((1600m, 1904m), (edited.TotalNet, edited.TotalGross));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Empty(removed.Lines);
        Assert.Equal(0m, removed.TotalGross);
    }

    [Fact]
    public async Task Drafts_NeedAnActiveCustomerOfTheOrganization()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        await client.PostAsync($"/api/v1/customers/{customer.Id}/archive", null, Ct);

        using var archived = await client.PostAsync("/api/v1/invoices", new { customerId = customer.Id }, Ct);
        using var unknown = await client.PostAsync("/api/v1/invoices", new { customerId = Guid.NewGuid() }, Ct);

        Assert.Equal(HttpStatusCode.Conflict, archived.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal("Billing.Invoice.Customer.NotFound", (await unknown.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task List_PagesNewestFirst_AndSearchesNumberAndCustomer()
    {
        var (client, customer) = await ReadyToInvoiceAsync();
        using var _ = client;
        var other = await client.CreateBillableCustomerAsync("Zeta Logistics", Ct);
        var first = await IssueAsync(client, await client.CreateIssuableDraftAsync(customer.Id, Ct));
        var second = await client.CreateIssuableDraftAsync(other.Id, Ct);
        var third = await client.CreateIssuableDraftAsync(customer.Id, Ct);

        var page1 = (await client.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices?limit=2", Ct))!;
        var page2 = (await client.Http.GetFromJsonAsync<InvoicePageDto>($"/api/v1/invoices?limit=2&cursor={page1.NextCursor}", Ct))!;
        var byNumber = (await client.Http.GetFromJsonAsync<InvoicePageDto>($"/api/v1/invoices?search={first.Number}", Ct))!;
        var byCustomer = (await client.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices?search=zeta", Ct))!;
        var drafts = (await client.Http.GetFromJsonAsync<InvoicePageDto>("/api/v1/invoices?status=draft", Ct))!;
        using var invalid = await client.Http.GetAsync("/api/v1/invoices?status=overdue", Ct);

        Assert.Equal([third.Id, second.Id], page1.Items.Select(i => i.Id));
        Assert.Equal([first.Id], page2.Items.Select(i => i.Id));
        Assert.Null(page2.NextCursor);
        Assert.Equal([first.Id], byNumber.Items.Select(i => i.Id));
        Assert.Equal([second.Id], byCustomer.Items.Select(i => i.Id));
        Assert.Equal([third.Id, second.Id], drafts.Items.Select(i => i.Id));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(("Acme GmbH", 119m), (page2.Items[0].CustomerName, page2.Items[0].AmountDue));
    }
}
