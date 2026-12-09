namespace NexusDesk.Catalog.Core.Domain;

/// <summary>Strongly typed product identifier (UUIDv7).</summary>
public readonly record struct ProductId(Guid Value)
{
    public static ProductId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
