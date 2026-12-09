using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.SharedKernel.Application;

/// <summary>
/// Who is making the current request. Implemented by the Identity module from the session cookie.
/// Modules use <see cref="TenantId"/> for their tenant query filters; it is never taken from client input.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The signed-in user, or null for anonymous requests.</summary>
    UserId? UserId { get; }

    /// <summary>The signed-in user's login name (email), or null for anonymous requests. Shown in the audit log.</summary>
    string? UserName { get; }

    /// <summary>The tenant the user is working in, or null for anonymous requests.</summary>
    TenantId? TenantId { get; }
}
