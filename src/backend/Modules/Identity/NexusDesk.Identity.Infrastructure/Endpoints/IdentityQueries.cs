using Microsoft.EntityFrameworkCore;
using NexusDesk.Identity.Infrastructure.Persistence;
using NexusDesk.SharedKernel.Application;

namespace NexusDesk.Identity.Infrastructure.Endpoints;

/// <summary>
/// Read side: projects straight from the database into response DTOs. Reads have no business rules,
/// so they skip the domain model (no aggregates loaded, no change tracking).
/// Tenant query filters still apply to every query here.
/// </summary>
internal sealed class IdentityQueries(IdentityModuleDbContext db, ICurrentUser currentUser)
{
    /// <summary>The signed-in user in their current tenant, in a single round trip.</summary>
    public async Task<MeResponse?> GetMeAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return null;
        }

        var userGuid = userId.Value;
        var row = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userGuid)
            .Select(u => new
            {
                u.Email,
                u.DisplayName,
                Role = db.Memberships.Where(m => m.UserId == userId).Select(m => (Core.Domain.TenantRole?)m.Role).FirstOrDefault(),
                Tenant = db.Tenants.Select(t => new { t.Id, t.Name, t.Slug, t.DefaultCurrency }).FirstOrDefault(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        // No membership or tenant visible: the session points at a tenant the user no longer belongs to.
        if (row?.Role is null || row.Tenant is null)
        {
            return null;
        }

        var tenant = new TenantResponse(row.Tenant.Id.Value, row.Tenant.Name, row.Tenant.Slug, row.Tenant.DefaultCurrency);
        return new MeResponse(userGuid, row.Email!, row.DisplayName, row.Role.Value.ToString(), tenant);
    }

    /// <summary>The current organization's company details.</summary>
    public Task<CompanyResponse> GetCompanyAsync(CancellationToken cancellationToken) =>
        db.Tenants
            .AsNoTracking()
            .Select(t => new CompanyResponse(
                t.Name, t.Company.Street, t.Company.PostalCode, t.Company.City, t.Company.Country, t.Company.VatId,
                t.Company.TaxNumber, t.Company.Email, t.Company.Phone, t.Company.Iban, t.Company.Bic, t.Company.BankName,
                t.Company.SmallBusiness, t.DefaultCurrency, EF.Property<uint>(t, IdentityModuleDbContext.Version)))
            .SingleAsync(cancellationToken);

    /// <summary>Members of the current tenant, oldest first. Two queries, independent of member count.</summary>
    public async Task<IReadOnlyList<MemberResponse>> GetMembersAsync(CancellationToken cancellationToken)
    {
        var memberships = await db.Memberships
            .AsNoTracking()
            .OrderBy(m => m.JoinedAt)
            .Select(m => new { m.UserId, m.Role, m.JoinedAt })
            .ToListAsync(cancellationToken);

        var userIds = memberships.Select(m => m.UserId.Value).ToList();
        var users = await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.Email })
            .ToDictionaryAsync(u => u.Id, cancellationToken);

        return memberships
            .Where(m => users.ContainsKey(m.UserId.Value))
            .Select(m =>
            {
                var user = users[m.UserId.Value];
                return new MemberResponse(user.Id, user.DisplayName, user.Email!, m.Role.ToString(), m.JoinedAt);
            })
            .ToList();
    }
}
