using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Xml.Linq;
using NexusDesk.Billing.Core.Application;
using NexusDesk.IntegrationTests.Infrastructure;

namespace NexusDesk.IntegrationTests;

/// <summary>
/// Invoice documents end to end: ZUGFeRD PDF and XRechnung XML for the VAT treatments, stored originals (GoBD),
/// draft previews, and the checks before issuing. Every generated file is also saved as a sample for the official
/// validators (see <see cref="EInvoiceSamples"/>).
/// </summary>
public sealed class EInvoiceEndpointTests(PostgresFixture postgres) : IAsyncDisposable
{
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly int Year = BillingCalendar.Today(TimeProvider.System).Year;

    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    private static string Url(Guid id, string suffix = "") => $"/api/v1/invoices/{id}{suffix}";

    /// <summary>An organization with everything XRechnung needs (contact data, IBAN, BIC).</summary>
    private async Task<ApiClient> OrganizationAsync(bool smallBusiness = false, string? vatId = "DE123456789", string? taxNumber = null)
    {
        var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("E-Invoice GmbH", Ct);
        var current = (await client.Http.GetFromJsonAsync<CompanyDto>("/api/v1/tenant/company", Ct))!;
        using var response = await client.SendAsync(HttpMethod.Put, "/api/v1/tenant/company", new
        {
            name = "Muster Software GmbH",
            street = "Lindenweg 2",
            postalCode = "80331",
            city = "München",
            country = "DE",
            vatId,
            taxNumber,
            email = "rechnung@muster.example",
            phone = "+49 89 123456",
            iban = "DE89 3704 0044 0532 0130 00",
            bic = "COBADEFFXXX",
            bankName = "Commerzbank",
            smallBusiness,
        }, current.ETag, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static async Task<CustomerDto> CustomerAsync(
        ApiClient client, string name, string country, string? vatId = null, string language = "de", string? email = "einkauf@kunde.example")
    {
        using var response = await client.PostAsync("/api/v1/customers", new
        {
            kind = "Company",
            name,
            vatId,
            email,
            language,
            billingAddress = new { street = "Hauptstraße 1", postalCode = "10115", city = "Berlin", country },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
    }

    /// <summary>A draft with a 19 % line, a 7 % line and a discount line, with header data set.</summary>
    private static async Task<InvoiceDto> DraftAsync(
        ApiClient client, CustomerDto customer, string? vatTreatment = null, string? buyerReference = "PO-4711", string? serviceEndDate = null)
    {
        var draft = await client.CreateDraftAsync(customer.Id, Ct);
        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/lines"),
            new { description = "Software development\nSprint 12, backend", quantity = 12.5m, unit = "HUR", unitPrice = 96.40m, taxRate = 19m }, null, Ct);
        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/lines"),
            new { description = "Handbook", quantity = 3m, unit = "H87", unitPrice = 24.90m, taxRate = 7m }, null, Ct);
        await client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/lines"),
            new { description = "Loyalty discount", quantity = 1m, unit = "LS", unitPrice = -50m, taxRate = 19m }, null, Ct);
        var current = await client.InvoiceAsync(HttpMethod.Get, Url(draft.Id), null, null, Ct);
        return await client.InvoiceAsync(HttpMethod.Put, Url(draft.Id), new
        {
            customerId = customer.Id,
            serviceDate = "2026-11-01",
            serviceEndDate,
            paymentTermDays = 14,
            notes = "Thank you for your trust.",
            vatTreatment,
            buyerReference,
        }, current.ETag, Ct);
    }

    private static Task<InvoiceDto> IssueAsync(ApiClient client, InvoiceDto draft) =>
        client.InvoiceAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct);

    private static async Task<byte[]> DownloadAsync(ApiClient client, string url, string contentType)
    {
        using var response = await client.Http.GetAsync(url, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        Assert.Equal(contentType, response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadAsByteArrayAsync(Ct);
    }

    private static async Task<(byte[] Pdf, XDocument XRechnung)> DocumentsAsync(ApiClient client, InvoiceDto invoice, string sample)
    {
        var pdf = await DownloadAsync(client, Url(invoice.Id, "/pdf"), "application/pdf");
        var xml = await DownloadAsync(client, Url(invoice.Id, "/xrechnung"), "application/xml");
        EInvoiceSamples.Save($"{sample}.pdf", pdf);
        EInvoiceSamples.Save($"{sample}.xml", xml);

        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        Assert.Contains("factur-x.xml", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal); // the embedded e-invoice
        return (pdf, XDocument.Load(new MemoryStream(xml)));
    }

    private static string Value(XDocument xml, params string[] path)
    {
        XElement? element = xml.Root;
        foreach (var name in path)
        {
            element = element?.Element(name == "SupplyChainTradeTransaction" || name == "ExchangedDocument" ? Rsm + name : Ram + name);
        }

        return element?.Value ?? throw new InvalidOperationException($"{string.Join('/', path)} missing");
    }

    private static IEnumerable<XElement> TaxBreakdown(XDocument xml) =>
        xml.Descendants(Ram + "ApplicableHeaderTradeSettlement").Elements(Ram + "ApplicableTradeTax");

    [Fact]
    public async Task StandardInvoice_HasZugferdPdf_AndXRechnung_WithTheInvoiceData()
    {
        using var client = await OrganizationAsync();
        var customer = await CustomerAsync(client, "Kunde Nord GmbH", "DE", vatId: "DE987654321");
        var invoice = await IssueAsync(client, await DraftAsync(client, customer));

        var (_, xml) = await DocumentsAsync(client, invoice, "01-standard-de");

        Assert.Equal(invoice.Number, Value(xml, "ExchangedDocument", "ID"));
        Assert.Equal("380", Value(xml, "ExchangedDocument", "TypeCode"));
        Assert.Equal("PO-4711", Value(xml, "SupplyChainTradeTransaction", "ApplicableHeaderTradeAgreement", "BuyerReference"));
        // 12.5 × 96.40 = 1205.00 and −50.00 at 19 % (1155.00 → 219.45); 3 × 24.90 = 74.70 at 7 % (5.23)
        Assert.Equal(
            [("S", "19", "1155.00", "219.45"), ("S", "7", "74.70", "5.23")],
            TaxBreakdown(xml).Select(t => (t.Element(Ram + "CategoryCode")!.Value, t.Element(Ram + "RateApplicablePercent")!.Value,
                t.Element(Ram + "BasisAmount")!.Value, t.Element(Ram + "CalculatedAmount")!.Value)));
        Assert.Equal(invoice.TotalGross.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            Value(xml, "SupplyChainTradeTransaction", "ApplicableHeaderTradeSettlement", "SpecifiedTradeSettlementHeaderMonetarySummation", "GrandTotalAmount"));
        // EN 16931 forbids negative prices: the discount is a negative quantity at a positive price.
        var discount = xml.Descendants(Ram + "IncludedSupplyChainTradeLineItem").Last();
        Assert.Equal(("-1", "50.00"), (discount.Descendants(Ram + "BilledQuantity").Single().Value, discount.Descendants(Ram + "ChargeAmount").Single().Value));
        Assert.Equal("DE89370400440532013000", xml.Descendants(Ram + "IBANID").Single().Value);
    }

    [Fact]
    public async Task IssuedDocuments_AreStoredOnce_AndNeverChange()
    {
        using var client = await OrganizationAsync();
        var customer = await CustomerAsync(client, "Kunde Süd GmbH", "DE");
        var invoice = await IssueAsync(client, await DraftAsync(client, customer));
        var firstPdf = await DownloadAsync(client, Url(invoice.Id, "/pdf"), "application/pdf");
        var firstXml = await DownloadAsync(client, Url(invoice.Id, "/xrechnung"), "application/xml");

        // Renaming the company afterwards must not alter the original documents.
        var company = (await client.Http.GetFromJsonAsync<CompanyDto>("/api/v1/tenant/company", Ct))!;
        using (var rename = await client.SendAsync(HttpMethod.Put, "/api/v1/tenant/company", company with { Name = "Renamed AG" }, company.ETag, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        }

        Assert.Equal(firstPdf, await DownloadAsync(client, Url(invoice.Id, "/pdf"), "application/pdf"));
        Assert.Equal(firstXml, await DownloadAsync(client, Url(invoice.Id, "/xrechnung"), "application/xml"));
    }

    [Fact]
    public async Task PdfDownload_IsNamedAfterTheInvoice()
    {
        using var client = await OrganizationAsync();
        var invoice = await IssueAsync(client, await DraftAsync(client, await CustomerAsync(client, "Kunde West GmbH", "DE")));

        using var inline = await client.Http.GetAsync(Url(invoice.Id, "/pdf"), Ct);
        using var download = await client.Http.GetAsync(Url(invoice.Id, "/pdf?download=true"), Ct);

        Assert.Equal("inline", inline.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal($"{invoice.Number}.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
    }

    [Fact]
    public async Task Drafts_HaveAPreviewPdf_ButNoEInvoice()
    {
        using var client = await OrganizationAsync();
        var draft = await DraftAsync(client, await CustomerAsync(client, "Kunde Ost GmbH", "DE"));

        var preview = await DownloadAsync(client, Url(draft.Id, "/pdf"), "application/pdf");
        EInvoiceSamples.Save("draft-preview.pdf", preview);
        using var xrechnung = await client.Http.GetAsync(Url(draft.Id, "/xrechnung"), Ct);

        Assert.DoesNotContain("factur-x.xml", Encoding.Latin1.GetString(preview), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, xrechnung.StatusCode);
        Assert.Equal("Billing.Invoice.EInvoice.Draft", (await xrechnung.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task XRechnung_NeedsContactData_ThePdfDoesNot()
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        await client.RegisterAsync("Minimal GmbH", Ct);
        await client.CompleteCompanyAsync(Ct); // address, VAT ID and IBAN, but no email or phone
        var customer = await CustomerAsync(client, "Kunde ohne Mail GmbH", "DE", email: null);
        var invoice = await IssueAsync(client, await DraftAsync(client, customer, buyerReference: null));

        var pdf = await DownloadAsync(client, Url(invoice.Id, "/pdf"), "application/pdf");
        EInvoiceSamples.Save("02-minimal-company.pdf", pdf);
        using var xrechnung = await client.Http.GetAsync(Url(invoice.Id, "/xrechnung"), Ct);

        Assert.Equal(HttpStatusCode.Conflict, xrechnung.StatusCode);
        var problem = (await xrechnung.Content.ReadFromJsonAsync<ProblemDto>(Ct))!;
        Assert.Equal("Billing.Invoice.XRechnung.Incomplete", problem.Code);
        Assert.Contains("your company email", problem.Detail, StringComparison.Ordinal);
        Assert.Contains("the customer's email", problem.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReverseCharge_ToAnEuBusiness_InEnglish()
    {
        using var client = await OrganizationAsync();
        var customer = await CustomerAsync(client, "Exemple SARL", "FR", vatId: "FR12345678901", language: "en");
        var draft = await DraftAsync(client, customer, vatTreatment: "ReverseCharge", serviceEndDate: "2026-11-30");
        Assert.Equal(("ReverseCharge", "en", 0m), (draft.VatTreatment, draft.Language, draft.TotalTax));

        var (_, xml) = await DocumentsAsync(client, await IssueAsync(client, draft), "03-reverse-charge-en");

        var tax = Assert.Single(TaxBreakdown(xml));
        Assert.Equal(("AE", "0", "VATEX-EU-AE"),
            (tax.Element(Ram + "CategoryCode")!.Value, tax.Element(Ram + "RateApplicablePercent")!.Value, tax.Element(Ram + "ExemptionReasonCode")!.Value));
        Assert.StartsWith("Reverse charge", tax.Element(Ram + "ExemptionReason")!.Value, StringComparison.Ordinal);
        Assert.Equal("20261130", xml.Descendants(Ram + "EndDateTime").Single().Value);
    }

    [Fact]
    public async Task ReverseCharge_IsRefused_ForAGermanCustomer()
    {
        using var client = await OrganizationAsync();
        var customer = await CustomerAsync(client, "Inland GmbH", "DE", vatId: "DE987654321");
        var draft = await DraftAsync(client, customer, vatTreatment: "ReverseCharge");

        using var response = await client.SendAsync(HttpMethod.Post, Url(draft.Id, "/issue"), null, draft.ETag, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Billing.Invoice.VatTreatment.EuCustomerRequired", (await response.Content.ReadFromJsonAsync<ProblemDto>(Ct))!.Code);
    }

    [Fact]
    public async Task IntraCommunitySupply_AndExport_AreVatFree()
    {
        using var client = await OrganizationAsync();
        var austrian = await CustomerAsync(client, "Beispiel GmbH Wien", "AT", vatId: "ATU12345678");
        var swiss = await CustomerAsync(client, "Beispiel AG Zürich", "CH");

        var (_, supply) = await DocumentsAsync(client, await IssueAsync(client, await DraftAsync(client, austrian, "IntraCommunitySupply")), "04-intra-eu-supply");
        var (_, export) = await DocumentsAsync(client, await IssueAsync(client, await DraftAsync(client, swiss, "Export")), "05-export");

        Assert.Equal("K", Assert.Single(TaxBreakdown(supply)).Element(Ram + "CategoryCode")!.Value);
        Assert.Equal("AT", supply.Descendants(Ram + "ShipToTradeParty").Single().Descendants(Ram + "CountryID").Single().Value);
        Assert.Equal("G", Assert.Single(TaxBreakdown(export)).Element(Ram + "CategoryCode")!.Value);
    }

    [Fact]
    public async Task SmallBusiness_DraftsStartWithoutVat_AndSayWhy()
    {
        using var client = await OrganizationAsync(smallBusiness: true, vatId: null, taxNumber: "143/123/45678");
        var customer = await CustomerAsync(client, "Privatkunde Meier", "DE");
        var draft = await DraftAsync(client, customer);
        Assert.Equal(("SmallBusiness", 0m), (draft.VatTreatment, draft.TotalTax));

        var (_, xml) = await DocumentsAsync(client, await IssueAsync(client, draft), "06-small-business");

        var tax = Assert.Single(TaxBreakdown(xml));
        Assert.Equal("E", tax.Element(Ram + "CategoryCode")!.Value);
        Assert.Contains("§ 19 UStG", tax.Element(Ram + "ExemptionReason")!.Value, StringComparison.Ordinal);
        // Without a VAT ID, the tax number identifies the seller.
        Assert.Equal("143/123/45678", xml.Descendants(Ram + "SellerTradeParty").Elements(Ram + "ID").Single().Value);
    }

    [Fact]
    public async Task Cancellation_IsACreditNote_ThatReferencesTheInvoice()
    {
        using var client = await OrganizationAsync();
        var customer = await CustomerAsync(client, "Storno Kunde GmbH", "DE");
        var invoice = await IssueAsync(client, await DraftAsync(client, customer));
        var cancelled = await client.InvoiceAsync(HttpMethod.Post, Url(invoice.Id, "/cancel"), null, invoice.ETag, Ct);
        var cancellation = await client.InvoiceAsync(HttpMethod.Get, Url(cancelled.CancelledBy!.Id), null, null, Ct);

        var (_, xml) = await DocumentsAsync(client, cancellation, "07-cancellation");

        Assert.Equal("381", Value(xml, "ExchangedDocument", "TypeCode"));
        Assert.Equal(invoice.Number, xml.Descendants(Ram + "InvoiceReferencedDocument").Elements(Ram + "IssuerAssignedID").Single().Value);
        // Credit notes carry positive amounts: the type says the money goes back.
        Assert.Equal(invoice.TotalGross.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            Value(xml, "SupplyChainTradeTransaction", "ApplicableHeaderTradeSettlement", "SpecifiedTradeSettlementHeaderMonetarySummation", "GrandTotalAmount"));
        Assert.Equal($"RE-{Year}-00002", cancellation.Number);
    }

    [Fact]
    public async Task Documents_OfAnotherOrganization_AreNotFound()
    {
        using var owner = await OrganizationAsync();
        var invoice = await IssueAsync(owner, await DraftAsync(owner, await CustomerAsync(owner, "Geheim GmbH", "DE")));
        using var other = await OrganizationAsync();

        using var pdf = await other.Http.GetAsync(Url(invoice.Id, "/pdf"), Ct);
        using var xml = await other.Http.GetAsync(Url(invoice.Id, "/xrechnung"), Ct);

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (pdf.StatusCode, xml.StatusCode));
    }
}
