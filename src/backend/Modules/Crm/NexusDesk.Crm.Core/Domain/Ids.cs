namespace NexusDesk.Crm.Core.Domain;

/// <summary>Strongly typed customer identifier (UUIDv7).</summary>
public readonly record struct CustomerId(Guid Value)
{
    public static CustomerId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}

/// <summary>Strongly typed contact identifier (UUIDv7).</summary>
public readonly record struct ContactId(Guid Value)
{
    public static ContactId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
