using Microsoft.EntityFrameworkCore;
using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Infrastructure.Persistence;

internal sealed class TenantRepository(IdentityModuleDbContext db) : ITenantRepository
{
    // Slugs are globally unique, so this check must look across tenants.
    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Slug == slug, cancellationToken);

    public void Add(Tenant tenant) => db.Tenants.Add(tenant);

    public async Task<Result<Tenant>> GetForUpdateAsync(TenantId tenantId, uint expectedVersion, CancellationToken cancellationToken)
    {
        var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            ?? throw new InvalidOperationException("The current organization was not found.");

        var version = db.Entry(tenant).Property<uint>(IdentityModuleDbContext.Version);
        if (version.CurrentValue != expectedVersion)
        {
            return IdentityErrors.TenantModified;
        }

        // The UPDATE then includes "WHERE xmin = expected": a save that races with another one fails.
        version.OriginalValue = expectedVersion;
        return tenant;
    }

    public async Task<IReadOnlyList<Membership>> GetMembershipsOfUserAsync(UserId userId, CancellationToken cancellationToken) =>
        await db.Memberships
            .IgnoreQueryFilters() // deliberate: at login no tenant is selected yet
            .AsNoTracking()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.JoinedAt)
            .ToListAsync(cancellationToken);
}

internal sealed class IdentityUnitOfWork(IdentityModuleDbContext db) : IIdentityUnitOfWork
{
    public async Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result
    {
        ArgumentNullException.ThrowIfNull(work);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await work(cancellationToken);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            await transaction.RollbackAsync(cancellationToken);
        }

        return result;
    }

    public async Task<Result> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return IdentityErrors.TenantModified;
        }
    }
}
