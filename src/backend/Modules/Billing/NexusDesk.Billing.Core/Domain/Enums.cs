namespace NexusDesk.Billing.Core.Domain;

/// <summary>An ordinary invoice, or the cancellation invoice ("Stornorechnung") that reverses one.</summary>
public enum InvoiceKind
{
    Invoice,
    Cancellation,
}

/// <summary>
/// Draft → Issued → PartiallyPaid → Paid, or Issued → Cancelled. Only drafts can be edited or deleted;
/// from Issued on an invoice is a fixed record (GoBD) and changes only its payment state.
/// </summary>
public enum InvoiceStatus
{
    Draft,
    Issued,
    PartiallyPaid,
    Paid,
    Cancelled,
}

public enum PaymentMethod
{
    BankTransfer,
    Cash,
    Card,
    Other,
}

/// <summary>
/// How VAT applies to the whole invoice. Only <see cref="Standard"/> charges VAT (at each line's rate); every other
/// treatment charges none, and the invoice must say why (see <see cref="VatCategories"/>).
/// </summary>
public enum VatTreatment
{
    /// <summary>German VAT at each line's rate (19 %, 7 %, 0 %).</summary>
    Standard,

    /// <summary>Kleinunternehmer, § 19 UStG: no VAT at all. Required exactly when the company uses the rule.</summary>
    SmallBusiness,

    /// <summary>Services to a business in another EU country: the recipient pays the VAT (§ 13b UStG, "reverse charge").</summary>
    ReverseCharge,

    /// <summary>Goods to a business in another EU country, VAT-exempt (§ 4 Nr. 1b, § 6a UStG).</summary>
    IntraCommunitySupply,

    /// <summary>Goods to a customer outside the EU, VAT-exempt (§ 4 Nr. 1a, § 6 UStG).</summary>
    Export,
}
