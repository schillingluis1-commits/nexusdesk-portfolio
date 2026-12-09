using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Billing.Core.Domain;

/// <summary>Money received for an invoice. Part of the <see cref="Invoice"/> aggregate.</summary>
public sealed class Payment : Entity<PaymentId>
{
    // For EF Core materialization.
    private Payment(PaymentId id, TenantId tenantId, InvoiceId invoiceId)
        : base(id)
    {
        TenantId = tenantId;
        InvoiceId = invoiceId;
    }

    internal Payment(
        PaymentId id, TenantId tenantId, InvoiceId invoiceId, decimal amount, DateOnly paidOn, PaymentMethod method,
        string? reference, DateTimeOffset recordedAt)
        : this(id, tenantId, invoiceId)
    {
        Amount = amount;
        PaidOn = paidOn;
        Method = method;
        Reference = reference;
        RecordedAt = recordedAt;
    }

    public TenantId TenantId { get; private set; }

    public InvoiceId InvoiceId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly PaidOn { get; private set; }

    public PaymentMethod Method { get; private set; }

    /// <summary>E.g. the bank statement reference.</summary>
    public string? Reference { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }
}
