namespace NexusDesk.Identity.Contracts;

/// <summary>
/// The current organization as a seller: what an invoice needs to show about who issued it.
/// <c>SmallBusiness</c>: Kleinunternehmer under § 19 UStG (no VAT on invoices).
/// </summary>
public sealed record CompanyInfo(
    string Name,
    string DefaultCurrency,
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
    bool SmallBusiness);

/// <summary>Read access to the organization of the current request.</summary>
public interface ICompanyDirectory
{
    Task<CompanyInfo> GetCurrentAsync(CancellationToken cancellationToken);
}
