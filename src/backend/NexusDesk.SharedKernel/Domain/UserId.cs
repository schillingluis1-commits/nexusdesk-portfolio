namespace NexusDesk.SharedKernel.Domain;

/// <summary>Strongly typed user identifier. Users exist across tenants; membership links them to a tenant.</summary>
public readonly record struct UserId(Guid Value)
{
    /// <summary>Creates a new time-ordered (UUIDv7) id.</summary>
    public static UserId New() => new(Guid.CreateVersion7());

    public override string ToString() => Value.ToString();
}
