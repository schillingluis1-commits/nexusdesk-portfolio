using Microsoft.EntityFrameworkCore;
using NexusDesk.Identity.Contracts;
using NexusDesk.Identity.Infrastructure.Persistence;

namespace NexusDesk.Identity.Infrastructure;

/// <summary>Identity.Contracts for other modules: the organization of the current request (tenant query filter).</summary>
internal sealed class CompanyDirectory(IdentityModuleDbContext db) : ICompanyDirectory
{
    public async Task<CompanyInfo> GetCurrentAsync(CancellationToken cancellationToken) =>
        await db.Tenants
            .AsNoTracking()
            .Select(t => new CompanyInfo(
                t.Name,
                t.DefaultCurrency,
                t.Company.Street,
                t.Company.PostalCode,
                t.Company.City,
                t.Company.Country,
                t.Company.VatId,
                t.Company.TaxNumber,
                t.Company.Email,
                t.Company.Phone,
                t.Company.Iban,
                t.Company.Bic,
                t.Company.BankName,
                t.Company.SmallBusiness))
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new InvalidOperationException("The current request has no organization.");
}
