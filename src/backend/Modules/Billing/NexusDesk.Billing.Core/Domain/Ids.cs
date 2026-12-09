namespace NexusDesk.Billing.Core.Domain;

/// <summary>Strongly typed invoice identifier (UUIDv7, so ids sort by creation time).</summary>
public readonly record struct InvoiceId(Guid Value) : IComparable<InvoiceId>
{
    public static InvoiceId New() => new(Guid.CreateVersion7());

    // Used by the invoice list's keyset pagination (newest first); translated to SQL on the uuid column.
    public static bool operator <(InvoiceId left, InvoiceId right) => left.Value < right.Value;

    public static bool operator >(InvoiceId left, InvoiceId right) => left.Value > right.Value;

    public static bool operator <=(InvoiceId left, InvoiceId right) => left.Value <= right.Value;

    public static bool operator >=(InvoiceId left, InvoiceId right) => left.Value >= right.Value;

    public int CompareTo(InvoiceId other) => Value.CompareTo(other.Value);

    public override string ToString() => Value.ToString();
}

public readonly record struct InvoiceLineId(Guid Value)
{
    public static InvoiceLineId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

public readonly record struct PaymentId(Guid Value)
{
    public static PaymentId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
