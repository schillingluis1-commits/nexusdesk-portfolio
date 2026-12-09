namespace NexusDesk.Identity.Core.Domain;

/// <summary>A user's role within one tenant. Stored as text; names must not change.</summary>
public enum TenantRole
{
    /// <summary>Full control, including billing and deleting the organization. Every tenant has at least one.</summary>
    Owner,

    /// <summary>Manages members and settings.</summary>
    Admin,

    /// <summary>Works with business data.</summary>
    Member,
}
