using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Billing.Core.Domain;

/// <summary>
/// One position on an invoice. Part of the <see cref="Invoice"/> aggregate. A line copies everything it shows
/// (also when it came from a product), so later product changes never alter an invoice.
/// </summary>
public sealed class InvoiceLine : Entity<InvoiceLineId>
{
    // For EF Core materialization.
    private InvoiceLine(InvoiceLineId id, TenantId tenantId, InvoiceId invoiceId)
        : base(id)
    {
        TenantId = tenantId;
        InvoiceId = invoiceId;
    }

    internal InvoiceLine(InvoiceLineId id, TenantId tenantId, InvoiceId invoiceId, int position, Guid? productId, LineDetails details)
        : this(id, tenantId, invoiceId)
    {
        Position = position;
        ProductId = productId;
        Apply(details);
    }

    public TenantId TenantId { get; private set; }

    public InvoiceId InvoiceId { get; private set; }

    /// <summary>1-based order on the invoice.</summary>
    public int Position { get; internal set; }

    /// <summary>The Catalog product the line was created from, if any. No foreign key: modules own their data.</summary>
    public Guid? ProductId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    /// <summary>Negative only on cancellation invoices.</summary>
    public decimal Quantity { get; private set; }

    public string Unit { get; private set; } = UnitCodes.Piece;

    public decimal UnitPrice { get; private set; }

    public decimal TaxRate { get; private set; }

    /// <summary>Quantity × unit price, rounded to cents.</summary>
    public decimal NetAmount { get; private set; }

    internal void Apply(LineDetails details)
    {
        Description = details.Description;
        Quantity = details.Quantity;
        Unit = details.Unit;
        UnitPrice = details.UnitPrice;
        TaxRate = details.TaxRate;
        NetAmount = InvoiceTotals.RoundCents(Quantity * UnitPrice);
    }

    /// <summary>The same line with the opposite sign, for a cancellation invoice.</summary>
    internal InvoiceLine Reversed(TenantId tenantId, InvoiceId invoiceId)
    {
        var line = new InvoiceLine(InvoiceLineId.New(), tenantId, invoiceId)
        {
            Position = Position,
            ProductId = ProductId,
            Description = Description,
            Quantity = -Quantity,
            Unit = Unit,
            UnitPrice = UnitPrice,
            TaxRate = TaxRate,
        };
        line.NetAmount = -NetAmount;
        return line;
    }
}
