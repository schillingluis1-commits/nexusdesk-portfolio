using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using NexusDesk.Billing.Core.Domain;

namespace NexusDesk.Billing.Infrastructure.Documents;

/// <summary>The invoice a cancellation invoice reverses, as e-invoices and documents reference it.</summary>
internal sealed record PrecedingInvoice(string Number, DateOnly IssueDate);

/// <summary>Which rules the e-invoice follows; the XML is the same structure (UN/CEFACT CII D16B) for both.</summary>
internal enum EInvoiceProfile
{
    /// <summary>EN 16931 core: embedded as factur-x.xml in ZUGFeRD PDFs.</summary>
    En16931,

    /// <summary>XRechnung 3.0 (German CIUS of EN 16931): stricter (contact data, electronic addresses, payment instructions).</summary>
    XRechnung,
}

/// <summary>
/// Writes an issued invoice as an EN 16931 e-invoice in CII syntax. A cancellation invoice becomes a credit note
/// (type 381) with positive amounts that references the reversed invoice: in e-invoices the document type, not
/// the sign, says that money goes back. Business terms (BT-…) are noted next to the elements; element order follows
/// the CII schema, which is strict about it.
/// </summary>
internal static class CiiInvoiceWriter
{
    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    private static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";

    public const string En16931Guideline = "urn:cen.eu:en16931:2017";
    public const string XRechnungGuideline = "urn:cen.eu:en16931:2017#compliant#urn:xeinkauf.de:kosit:xrechnung_3.0";
    private const string PeppolBillingProcess = "urn:fdc:peppol.eu:2017:poacc:billing:01:1.0";

    /// <summary>What XRechnung needs beyond an issued invoice; empty when the invoice can be written as XRechnung.</summary>
    public static IReadOnlyList<string> MissingForXRechnung(Invoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(invoice.Issuer.Email))
        {
            missing.Add("your company email");
        }

        if (string.IsNullOrWhiteSpace(invoice.Issuer.Phone))
        {
            missing.Add("your company phone number");
        }

        if (string.IsNullOrWhiteSpace(invoice.Issuer.Iban))
        {
            missing.Add("your IBAN");
        }

        if (string.IsNullOrWhiteSpace(invoice.Recipient.Email))
        {
            missing.Add("the customer's email");
        }

        return missing;
    }

    public static byte[] Write(Invoice invoice, PrecedingInvoice? preceding, EInvoiceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        if (invoice.Status == InvoiceStatus.Draft || invoice.Number is null || invoice.IssueDate is not { } issueDate)
        {
            throw new InvalidOperationException("Only issued invoices have an e-invoice.");
        }

        var texts = DocumentTexts.For(invoice.Language);
        var isCreditNote = invoice.Kind == InvoiceKind.Cancellation;
        var sign = isCreditNote ? -1m : 1m;
        var currency = invoice.Currency;

        var notes = new List<string>();
        if (isCreditNote && preceding is not null)
        {
            notes.Add(string.Format(texts.Culture, texts.CancelsInvoice, preceding.Number, texts.FormatDate(preceding.IssueDate)));
        }

        if (invoice.Notes is not null)
        {
            notes.Add(invoice.Notes);
        }

        var root = new XElement(Rsm + "CrossIndustryInvoice",
            new XAttribute(XNamespace.Xmlns + "rsm", Rsm),
            new XAttribute(XNamespace.Xmlns + "ram", Ram),
            new XAttribute(XNamespace.Xmlns + "udt", Udt),
            new XAttribute(XNamespace.Xmlns + "qdt", Qdt),
            new XElement(Rsm + "ExchangedDocumentContext",
                profile == EInvoiceProfile.XRechnung
                    ? new XElement(Ram + "BusinessProcessSpecifiedDocumentContextParameter", new XElement(Ram + "ID", PeppolBillingProcess)) // BT-23
                    : null,
                new XElement(Ram + "GuidelineSpecifiedDocumentContextParameter", // BT-24
                    new XElement(Ram + "ID", profile == EInvoiceProfile.XRechnung ? XRechnungGuideline : En16931Guideline))),
            new XElement(Rsm + "ExchangedDocument",
                new XElement(Ram + "ID", invoice.Number), // BT-1
                new XElement(Ram + "TypeCode", isCreditNote ? "381" : "380"), // BT-3: credit note / commercial invoice
                new XElement(Ram + "IssueDateTime", DateElement(Udt, issueDate)), // BT-2
                notes.Select(note => new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", note)))), // BT-22
            new XElement(Rsm + "SupplyChainTradeTransaction",
                invoice.Lines.OrderBy(l => l.Position).Select(line => Line(invoice, line, sign)),
                Agreement(invoice, profile),
                Delivery(invoice),
                Settlement(invoice, preceding, texts, sign, currency, issueDate)));

        var document = new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    private static XElement Line(Invoice invoice, InvoiceLine line, decimal sign)
    {
        // EN 16931 forbids negative prices (BR-27): a discount line is written as a negative quantity instead.
        var quantity = sign * line.Quantity;
        var price = line.UnitPrice;
        if (price < 0)
        {
            price = -price;
            quantity = -quantity;
        }

        var rate = VatCategories.EffectiveRate(invoice.VatTreatment, line.TaxRate);
        var descriptionLines = line.Description.Split('\n', 2);

        return new XElement(Ram + "IncludedSupplyChainTradeLineItem",
            new XElement(Ram + "AssociatedDocumentLineDocument",
                new XElement(Ram + "LineID", line.Position.ToString(CultureInfo.InvariantCulture))), // BT-126
            new XElement(Ram + "SpecifiedTradeProduct",
                new XElement(Ram + "Name", descriptionLines[0].Trim()), // BT-153
                descriptionLines.Length > 1 && !string.IsNullOrWhiteSpace(descriptionLines[1])
                    ? new XElement(Ram + "Description", descriptionLines[1].Trim()) // BT-154
                    : null),
            new XElement(Ram + "SpecifiedLineTradeAgreement",
                new XElement(Ram + "NetPriceProductTradePrice",
                    new XElement(Ram + "ChargeAmount", Price(price)))), // BT-146
            new XElement(Ram + "SpecifiedLineTradeDelivery",
                new XElement(Ram + "BilledQuantity", new XAttribute("unitCode", line.Unit), Quantity(quantity))), // BT-129/130
            new XElement(Ram + "SpecifiedLineTradeSettlement",
                new XElement(Ram + "ApplicableTradeTax",
                    new XElement(Ram + "TypeCode", "VAT"),
                    new XElement(Ram + "CategoryCode", VatCategories.Code(invoice.VatTreatment, rate)), // BT-151
                    new XElement(Ram + "RateApplicablePercent", Rate(rate))), // BT-152
                new XElement(Ram + "SpecifiedTradeSettlementLineMonetarySummation",
                    new XElement(Ram + "LineTotalAmount", Amount(sign * line.NetAmount))))); // BT-131
    }

    private static XElement Agreement(Invoice invoice, EInvoiceProfile profile)
    {
        var issuer = invoice.Issuer;
        var recipient = invoice.Recipient;

        return new XElement(Ram + "ApplicableHeaderTradeAgreement",
            // BT-10: the customer's reference (Leitweg-ID for authorities); XRechnung requires one, so the customer number stands in.
            new XElement(Ram + "BuyerReference", invoice.BuyerReference ?? recipient.CustomerNumber),
            new XElement(Ram + "SellerTradeParty",
                // BT-29: without a VAT ID, the tax number identifies the seller (BR-CO-26 needs one of them).
                string.IsNullOrWhiteSpace(issuer.VatId) && issuer.TaxNumber is not null ? new XElement(Ram + "ID", issuer.TaxNumber) : null,
                new XElement(Ram + "Name", issuer.Name), // BT-27
                profile == EInvoiceProfile.XRechnung || issuer.Email is not null || issuer.Phone is not null
                    ? new XElement(Ram + "DefinedTradeContact", // BG-6
                        new XElement(Ram + "PersonName", issuer.Name), // BT-41
                        issuer.Phone is not null
                            ? new XElement(Ram + "TelephoneUniversalCommunication", new XElement(Ram + "CompleteNumber", issuer.Phone)) // BT-42
                            : null,
                        issuer.Email is not null
                            ? new XElement(Ram + "EmailURIUniversalCommunication", new XElement(Ram + "URIID", issuer.Email)) // BT-43
                            : null)
                    : null,
                Address(issuer.PostalCode, issuer.Street, issuer.City, issuer.Country), // BG-5
                issuer.Email is not null ? ElectronicAddress(issuer.Email) : null, // BT-34
                issuer.VatId is not null ? TaxRegistration("VA", issuer.VatId) : null, // BT-31
                issuer.TaxNumber is not null ? TaxRegistration("FC", issuer.TaxNumber) : null), // BT-32
            new XElement(Ram + "BuyerTradeParty",
                new XElement(Ram + "ID", recipient.CustomerNumber), // BT-46
                new XElement(Ram + "Name", recipient.Name), // BT-44
                Address(recipient.PostalCode, recipient.Street, recipient.City, recipient.Country), // BG-8
                recipient.Email is not null ? ElectronicAddress(recipient.Email) : null, // BT-49
                recipient.VatId is not null ? TaxRegistration("VA", recipient.VatId) : null)); // BT-48
    }

    private static XElement Delivery(Invoice invoice) =>
        new(Ram + "ApplicableHeaderTradeDelivery",
            // BG-13: where the goods or services went (intra-EU supplies must name the country, BR-IC-12).
            new XElement(Ram + "ShipToTradeParty",
                new XElement(Ram + "Name", invoice.Recipient.Name),
                Address(invoice.Recipient.PostalCode, invoice.Recipient.Street, invoice.Recipient.City, invoice.Recipient.Country)),
            invoice.ServiceEndDate is null && invoice.ServiceDate is { } serviceDate
                ? new XElement(Ram + "ActualDeliverySupplyChainEvent",
                    new XElement(Ram + "OccurrenceDateTime", DateElement(Udt, serviceDate))) // BT-72
                : null);

    private static XElement Settlement(
        Invoice invoice, PrecedingInvoice? preceding, DocumentTexts texts, decimal sign, string currency, DateOnly issueDate)
    {
        var issuer = invoice.Issuer;
        var exemptionReason = texts.VatNote(invoice.VatTreatment);
        var exemptionCode = VatCategories.ExemptionCode(invoice.VatTreatment);
        var groups = InvoiceTotals.TaxGroups(invoice.VatTreatment, invoice.Lines.Select(l => (l.NetAmount, l.TaxRate)));
        var dueDate = invoice.DueDate ?? issueDate;
        var paymentTerms = invoice.Kind == InvoiceKind.Cancellation && preceding is not null
            ? string.Format(texts.Culture, texts.CancelsInvoice, preceding.Number, texts.FormatDate(preceding.IssueDate))
            : string.Format(texts.Culture, texts.PaymentDue, texts.FormatDate(dueDate));

        return new XElement(Ram + "ApplicableHeaderTradeSettlement",
            new XElement(Ram + "InvoiceCurrencyCode", currency), // BT-5
            issuer.Iban is not null
                ? new XElement(Ram + "SpecifiedTradeSettlementPaymentMeans", // BG-16
                    new XElement(Ram + "TypeCode", "58"), // BT-81: SEPA credit transfer
                    new XElement(Ram + "PayeePartyCreditorFinancialAccount",
                        new XElement(Ram + "IBANID", issuer.Iban), // BT-84
                        new XElement(Ram + "AccountName", issuer.Name)), // BT-85
                    issuer.Bic is not null
                        ? new XElement(Ram + "PayeeSpecifiedCreditorFinancialInstitution", new XElement(Ram + "BICID", issuer.Bic)) // BT-86
                        : null)
                : null,
            groups.Select(group => new XElement(Ram + "ApplicableTradeTax", // BG-23
                new XElement(Ram + "CalculatedAmount", Amount(sign * group.Tax)), // BT-117
                new XElement(Ram + "TypeCode", "VAT"),
                group.Category is "S" or "Z" ? null : new XElement(Ram + "ExemptionReason", exemptionReason), // BT-120
                new XElement(Ram + "BasisAmount", Amount(sign * group.Net)), // BT-116
                new XElement(Ram + "CategoryCode", group.Category), // BT-118
                exemptionCode is not null ? new XElement(Ram + "ExemptionReasonCode", exemptionCode) : null, // BT-121
                new XElement(Ram + "RateApplicablePercent", Rate(group.Rate)))), // BT-119
            invoice.ServiceEndDate is { } end && invoice.ServiceDate is { } start
                ? new XElement(Ram + "BillingSpecifiedPeriod", // BG-14
                    new XElement(Ram + "StartDateTime", DateElement(Udt, start)), // BT-73
                    new XElement(Ram + "EndDateTime", DateElement(Udt, end))) // BT-74
                : null,
            new XElement(Ram + "SpecifiedTradePaymentTerms",
                new XElement(Ram + "Description", paymentTerms), // BT-20
                new XElement(Ram + "DueDateDateTime", DateElement(Udt, dueDate))), // BT-9
            new XElement(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation", // BG-22
                new XElement(Ram + "LineTotalAmount", Amount(sign * invoice.TotalNet)), // BT-106
                new XElement(Ram + "TaxBasisTotalAmount", Amount(sign * invoice.TotalNet)), // BT-109
                new XElement(Ram + "TaxTotalAmount", new XAttribute("currencyID", currency), Amount(sign * invoice.TotalTax)), // BT-110
                new XElement(Ram + "GrandTotalAmount", Amount(sign * invoice.TotalGross)), // BT-112
                // The document states what was invoiced; payments recorded later don't change it.
                new XElement(Ram + "DuePayableAmount", Amount(sign * invoice.TotalGross))), // BT-115
            preceding is not null
                ? new XElement(Ram + "InvoiceReferencedDocument", // BG-3
                    new XElement(Ram + "IssuerAssignedID", preceding.Number), // BT-25
                    new XElement(Ram + "FormattedIssueDateTime", DateElement(Qdt, preceding.IssueDate))) // BT-26
                : null);
    }

    private static XElement Address(string? postalCode, string? street, string? city, string? country) =>
        new(Ram + "PostalTradeAddress",
            postalCode is not null ? new XElement(Ram + "PostcodeCode", postalCode) : null,
            street is not null ? new XElement(Ram + "LineOne", street) : null,
            city is not null ? new XElement(Ram + "CityName", city) : null,
            new XElement(Ram + "CountryID", country));

    private static XElement ElectronicAddress(string email) =>
        new(Ram + "URIUniversalCommunication", new XElement(Ram + "URIID", new XAttribute("schemeID", "EM"), email));

    private static XElement TaxRegistration(string scheme, string id) =>
        new(Ram + "SpecifiedTaxRegistration", new XElement(Ram + "ID", new XAttribute("schemeID", scheme), id));

    private static XElement DateElement(XNamespace ns, DateOnly date) =>
        new(ns + "DateTimeString", new XAttribute("format", "102"), date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));

    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Price(decimal value) => value.ToString("0.00##", CultureInfo.InvariantCulture);

    private static string Quantity(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Rate(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
