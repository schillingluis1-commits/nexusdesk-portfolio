namespace NexusDesk.Billing.Infrastructure.Endpoints;

// HTTP request/response DTOs of the Billing module. Domain types never cross the API boundary.
// Amounts are in the invoice currency; prices are net; tax rates in percent; units are UN/ECE Rec. 20 codes;
// dates are calendar dates ("2026-12-08").

public sealed record CreateInvoiceRequest(Guid? CustomerId);

/// <summary>
/// Draft header. <c>VatTreatment</c>: Standard, SmallBusiness, ReverseCharge, IntraCommunitySupply or Export;
/// <c>Language</c>: "de" or "en" (both keep their value when null). <c>BuyerReference</c>: the customer's reference
/// or Leitweg-ID.
/// </summary>
public sealed record InvoiceDraftRequest(
    Guid? CustomerId,
    DateOnly? ServiceDate,
    DateOnly? ServiceEndDate,
    int? PaymentTermDays,
    string? Notes,
    string? VatTreatment = null,
    string? Language = null,
    string? BuyerReference = null);

/// <summary>With <c>ProductId</c>, empty fields are taken from the product; without, all fields are required.</summary>
public sealed record InvoiceLineRequest(Guid? ProductId, string? Description, decimal? Quantity, string? Unit, decimal? UnitPrice, decimal? TaxRate);

/// <summary><c>Method</c>: BankTransfer, Cash, Card or Other.</summary>
public sealed record PaymentRequest(decimal? Amount, DateOnly? PaidOn, string? Method, string? Reference);

public sealed record InvoiceSummaryResponse(
    Guid Id,
    string Kind,
    string? Number,
    string Status,
    string CustomerName,
    string CustomerNumber,
    DateOnly? IssueDate,
    DateOnly? DueDate,
    decimal TotalGross,
    decimal AmountDue,
    string Currency);

/// <summary>One page of invoices, newest first. Pass <c>NextCursor</c> as <c>cursor</c> to get the next page; null means last page.</summary>
public sealed record InvoiceListResponse(IReadOnlyList<InvoiceSummaryResponse> Items, string? NextCursor);

public sealed record RecipientDto(
    string CustomerNumber, string Name, string? VatId, string? Street, string? PostalCode, string? City, string? Country, string? Email);

public sealed record IssuerDto(
    string? Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, bool SmallBusiness);

public sealed record InvoiceLineResponse(
    Guid Id, int Position, Guid? ProductId, string Description, decimal Quantity, string Unit, decimal UnitPrice, decimal TaxRate, decimal NetAmount);

/// <summary>VAT per category and rate. <c>Category</c>: S, Z, E, AE, K or G (EN 16931).</summary>
public sealed record TaxGroupResponse(string Category, decimal Rate, decimal Net, decimal Tax);

public sealed record PaymentResponse(Guid Id, decimal Amount, DateOnly PaidOn, string Method, string? Reference);

public sealed record InvoiceReference(Guid Id, string? Number);

/// <summary>
/// An invoice with lines, tax breakdown and payments. <c>Issuer</c> is null for drafts. <c>Version</c> equals the
/// ETag header; send it back in If-Match when changing the invoice.
/// </summary>
public sealed record InvoiceDetailResponse(
    Guid Id,
    string Kind,
    string? Number,
    string Status,
    string Currency,
    Guid CustomerId,
    RecipientDto Recipient,
    IssuerDto? Issuer,
    DateOnly? IssueDate,
    DateOnly? ServiceDate,
    DateOnly? ServiceEndDate,
    int PaymentTermDays,
    DateOnly? DueDate,
    string? Notes,
    string VatTreatment,
    string Language,
    string? BuyerReference,
    IReadOnlyList<InvoiceLineResponse> Lines,
    IReadOnlyList<TaxGroupResponse> Taxes,
    decimal TotalNet,
    decimal TotalTax,
    decimal TotalGross,
    decimal AmountPaid,
    decimal AmountDue,
    IReadOnlyList<PaymentResponse> Payments,
    InvoiceReference? CancelsInvoice,
    InvoiceReference? CancelledBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);
