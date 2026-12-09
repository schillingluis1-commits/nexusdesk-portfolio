namespace NexusDesk.SharedKernel.Domain;

/// <summary>Strongly typed tenant identifier. Prevents mixing up tenant ids with other Guids.</summary>
public readonly record struct TenantId(Guid Value)
{
    /// <summary>Creates a new time-ordered (UUIDv7) id; index-friendly in PostgreSQL B-trees.</summary>
    public static TenantId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
