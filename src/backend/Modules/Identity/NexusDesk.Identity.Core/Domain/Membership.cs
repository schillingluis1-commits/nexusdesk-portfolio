using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Identity.Core.Domain;

/// <summary>Links a user to a tenant with a role. Part of the <see cref="Tenant"/> aggregate; identified by (TenantId, UserId).</summary>
public sealed class Membership
{
    internal Membership(TenantId tenantId, UserId userId, TenantRole role, DateTimeOffset joinedAt)
    {
        TenantId = tenantId;
        UserId = userId;
        Role = role;
        JoinedAt = joinedAt;
    }

    public TenantId TenantId { get; private set; }

    public UserId UserId { get; private set; }

    public TenantRole Role { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    internal void ChangeRole(TenantRole role) => Role = role;
}
