namespace NexusDesk.Billing.Core.Domain;

/// <summary>
/// Who the invoice is for, copied from CRM. Drafts keep it current; issuing freezes it, so later changes to the
/// customer never alter an issued invoice.
/// </summary>
/// <param name="Email">Where e-invoices go (XRechnung: the buyer's electronic address).</param>
public sealed record Recipient(
    string CustomerNumber, string Name, string? VatId, string? Street, string? PostalCode, string? City, string? Country,
    string? Email = null)
{
    /// <summary>§ 14 UStG: full name and address of the recipient.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Street) && !string.IsNullOrWhiteSpace(PostalCode)
        && !string.IsNullOrWhiteSpace(City) && !string.IsNullOrWhiteSpace(Country);
}

/// <summary>Who issued the invoice: the organization's company details, frozen when the invoice is issued.</summary>
/// <param name="SmallBusiness">Kleinunternehmer (§ 19 UStG) when the invoice was issued.</param>
public sealed record Issuer(
    string? Name,
    string? Street,
    string? PostalCode,
    string? City,
    string? Country,
    string? VatId,
    string? TaxNumber,
    string? Email,
    string? Phone,
    string? Iban,
    string? Bic,
    string? BankName,
    bool SmallBusiness = false)
{
    /// <summary>Drafts have no issuer yet.</summary>
    public static readonly Issuer None = new(null, null, null, null, null, null, null, null, null, null, null, null);

    /// <summary>§ 14 UStG: full name and address of the seller and its VAT ID or tax number.</summary>
    public bool IsComplete =>
        !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Street) && !string.IsNullOrWhiteSpace(PostalCode)
        && !string.IsNullOrWhiteSpace(City) && !string.IsNullOrWhiteSpace(Country)
        && (!string.IsNullOrWhiteSpace(VatId) || !string.IsNullOrWhiteSpace(TaxNumber));
}
