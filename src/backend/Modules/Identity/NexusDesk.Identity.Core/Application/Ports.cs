using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Application;

/// <summary>User accounts and credentials (implemented with ASP.NET Core Identity in Infrastructure).</summary>
public interface IUserAccounts
{
    /// <summary>Creates an account. Fails with <see cref="IdentityErrors.EmailTaken"/> or a password-policy error.</summary>
    Task<Result> CreateAsync(UserId id, string email, string password, string displayName, CancellationToken cancellationToken);

    /// <summary>Checks credentials and applies lockout after repeated failures.</summary>
    Task<Result<UserId>> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken);
}

public interface ITenantRepository
{
    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);

    void Add(Tenant tenant);

    /// <summary>
    /// Loads the current tenant for a change; fails with <see cref="IdentityErrors.TenantModified"/> if its stored
    /// version differs from <paramref name="expectedVersion"/>, and makes the following save fail the same way if
    /// someone else saves first.
    /// </summary>
    Task<Result<Tenant>> GetForUpdateAsync(TenantId tenantId, uint expectedVersion, CancellationToken cancellationToken);

    /// <summary>All memberships of a user across tenants, oldest first. The only cross-tenant read; used at login.</summary>
    Task<IReadOnlyList<Membership>> GetMembershipsOfUserAsync(UserId userId, CancellationToken cancellationToken);
}

public interface IIdentityUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in one database transaction; commits only if it returns success.</summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result;

    /// <summary>Saves all changes; fails with <see cref="IdentityErrors.TenantModified"/> on a concurrent update.</summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>What a session is bound to: one user working in one tenant with one role.</summary>
public sealed record SessionInfo(UserId UserId, TenantId TenantId, TenantRole Role);
