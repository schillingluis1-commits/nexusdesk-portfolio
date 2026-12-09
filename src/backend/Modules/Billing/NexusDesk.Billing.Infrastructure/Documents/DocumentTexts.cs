using System.Globalization;
using NexusDesk.Billing.Core.Domain;

namespace NexusDesk.Billing.Infrastructure.Documents;

/// <summary>
/// Everything an invoice document says in words, in German or English, and how it writes numbers and dates.
/// The legally required wording for VAT exemptions is kept close to the law's own terms (§ 14a UStG).
/// </summary>
internal sealed record DocumentTexts
{
    public static readonly DocumentTexts German = new()
    {
        Culture = CultureInfo.GetCultureInfo("de-DE"),
        DateFormat = "dd.MM.yyyy",
        Invoice = "Rechnung",
        Cancellation = "Stornorechnung",
        DraftMark = "ENTWURF – keine gültige Rechnung",
        InvoiceNumber = "Rechnungsnr.",
        CancellationNumber = "Storno-Nr.",
        Date = "Rechnungsdatum",
        ServiceDate = "Leistungsdatum",
        ServicePeriod = "Leistungszeitraum",
        CustomerNumber = "Kundennr.",
        YourReference = "Ihre Referenz",
        Position = "Pos.",
        Description = "Beschreibung",
        Quantity = "Menge",
        UnitPrice = "Einzelpreis",
        Vat = "USt.",
        Amount = "Betrag",
        NetTotal = "Summe netto",
        VatLine = "Umsatzsteuer {0} %",
        Total = "Gesamtbetrag",
        VatId = "USt-IdNr.",
        TaxNumber = "Steuernummer",
        CustomerVatId = "USt-IdNr. des Kunden",
        Iban = "IBAN",
        Bic = "BIC",
        Email = "E-Mail",
        Phone = "Telefon",
        Page = "Seite {0} von {1}",
        Greeting = "Vielen Dank für Ihren Auftrag. Wir berechnen Ihnen folgende Leistungen:",
        PaymentDue = "Bitte überweisen Sie den Gesamtbetrag bis zum {0} ohne Abzug.",
        PaymentDueWithReference = "Bitte überweisen Sie den Gesamtbetrag bis zum {0} ohne Abzug unter Angabe der Rechnungsnummer {1}.",
        CancelsInvoice = "Diese Stornorechnung hebt die Rechnung {0} vom {1} vollständig auf.",
        SmallBusinessNote = "Gemäß § 19 UStG wird keine Umsatzsteuer berechnet.",
        ReverseChargeNote = "Steuerschuldnerschaft des Leistungsempfängers (Reverse Charge).",
        IntraCommunitySupplyNote = "Steuerfreie innergemeinschaftliche Lieferung (§ 4 Nr. 1 Buchst. b UStG).",
        ExportNote = "Steuerfreie Ausfuhrlieferung (§ 4 Nr. 1 Buchst. a UStG).",
        Units = new Dictionary<string, string>
        {
            ["H87"] = "Stück", ["HUR"] = "Std.", ["DAY"] = "Tag(e)", ["WEE"] = "Woche(n)", ["MON"] = "Monat(e)", ["ANN"] = "Jahr(e)",
            ["KGM"] = "kg", ["MTR"] = "m", ["MTK"] = "m²", ["LTR"] = "l", ["KWH"] = "kWh", ["LS"] = "pauschal",
        },
    };

    public static readonly DocumentTexts English = new()
    {
        Culture = CultureInfo.GetCultureInfo("en-GB"),
        DateFormat = "d MMM yyyy",
        Invoice = "Invoice",
        Cancellation = "Cancellation invoice",
        DraftMark = "DRAFT – not a valid invoice",
        InvoiceNumber = "Invoice no.",
        CancellationNumber = "Cancellation no.",
        Date = "Invoice date",
        ServiceDate = "Date of supply",
        ServicePeriod = "Period of supply",
        CustomerNumber = "Customer no.",
        YourReference = "Your reference",
        Position = "Item",
        Description = "Description",
        Quantity = "Quantity",
        UnitPrice = "Unit price",
        Vat = "VAT",
        Amount = "Amount",
        NetTotal = "Net total",
        VatLine = "VAT {0} %",
        Total = "Total",
        VatId = "VAT ID",
        TaxNumber = "Tax number",
        CustomerVatId = "Customer VAT ID",
        Iban = "IBAN",
        Bic = "BIC",
        Email = "Email",
        Phone = "Phone",
        Page = "Page {0} of {1}",
        Greeting = "Thank you for your order. We invoice you for the following:",
        PaymentDue = "Please transfer the total amount by {0} without deduction.",
        PaymentDueWithReference = "Please transfer the total amount by {0} without deduction, quoting invoice number {1}.",
        CancelsInvoice = "This cancellation invoice fully reverses invoice {0} dated {1}.",
        SmallBusinessNote = "No VAT is charged under the small-business exemption (§ 19 UStG).",
        ReverseChargeNote = "Reverse charge: VAT to be accounted for by the recipient (Art. 196 VAT Directive).",
        IntraCommunitySupplyNote = "VAT-exempt intra-Community supply of goods (Art. 138 VAT Directive).",
        ExportNote = "VAT-exempt export outside the EU (Art. 146 VAT Directive).",
        Units = new Dictionary<string, string>
        {
            ["H87"] = "pcs", ["HUR"] = "h", ["DAY"] = "day(s)", ["WEE"] = "week(s)", ["MON"] = "month(s)", ["ANN"] = "year(s)",
            ["KGM"] = "kg", ["MTR"] = "m", ["MTK"] = "m²", ["LTR"] = "l", ["KWH"] = "kWh", ["LS"] = "lump sum",
        },
    };

    public required CultureInfo Culture { get; init; }
    public required string DateFormat { get; init; }
    public required string Invoice { get; init; }
    public required string Cancellation { get; init; }
    public required string DraftMark { get; init; }
    public required string InvoiceNumber { get; init; }
    public required string CancellationNumber { get; init; }
    public required string Date { get; init; }
    public required string ServiceDate { get; init; }
    public required string ServicePeriod { get; init; }
    public required string CustomerNumber { get; init; }
    public required string YourReference { get; init; }
    public required string Position { get; init; }
    public required string Description { get; init; }
    public required string Quantity { get; init; }
    public required string UnitPrice { get; init; }
    public required string Vat { get; init; }
    public required string Amount { get; init; }
    public required string NetTotal { get; init; }
    public required string VatLine { get; init; }
    public required string Total { get; init; }
    public required string VatId { get; init; }
    public required string TaxNumber { get; init; }
    public required string CustomerVatId { get; init; }
    public required string Iban { get; init; }
    public required string Bic { get; init; }
    public required string Email { get; init; }
    public required string Phone { get; init; }
    public required string Page { get; init; }
    public required string Greeting { get; init; }
    public required string PaymentDue { get; init; }
    public required string PaymentDueWithReference { get; init; }
    public required string CancelsInvoice { get; init; }
    public required string SmallBusinessNote { get; init; }
    public required string ReverseChargeNote { get; init; }
    public required string IntraCommunitySupplyNote { get; init; }
    public required string ExportNote { get; init; }
    public required IReadOnlyDictionary<string, string> Units { get; init; }

    public static DocumentTexts For(string language) => language == "en" ? English : German;

    /// <summary>The note every invoice without VAT must carry; null for standard VAT.</summary>
    public string? VatNote(VatTreatment treatment) => treatment switch
    {
        VatTreatment.SmallBusiness => SmallBusinessNote,
        VatTreatment.ReverseCharge => ReverseChargeNote,
        VatTreatment.IntraCommunitySupply => IntraCommunitySupplyNote,
        VatTreatment.Export => ExportNote,
        _ => null,
    };

    public string FormatDate(DateOnly? date) => date?.ToString(DateFormat, Culture) ?? string.Empty;

    /// <summary>"1.234,56 €" / "1,234.56 €"; other currencies with their ISO code.</summary>
    public string FormatMoney(decimal amount, string currency, int maxDecimals = 2)
    {
        var format = maxDecimals > 2 ? "#,##0.00" + new string('#', maxDecimals - 2) : "#,##0.00";
        return $"{amount.ToString(format, Culture)} {(currency == "EUR" ? "€" : currency)}";
    }

    public string FormatNumber(decimal value) => value.ToString("#,##0.####", Culture);

    public string FormatRate(decimal rate) => rate.ToString("0.##", Culture);

    public string UnitName(string code) => Units.TryGetValue(code, out var name) ? name : code;
}
