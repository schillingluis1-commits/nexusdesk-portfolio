using Microsoft.EntityFrameworkCore;
using NexusDesk.Crm.Contracts;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.Crm.Infrastructure.Persistence;

namespace NexusDesk.Crm.Infrastructure;

/// <summary>Crm.Contracts for other modules. Tenant query filters apply: other tenants' customers are never found.</summary>
internal sealed class CustomerDirectory(CrmDbContext db) : ICustomerDirectory
{
    public Task<CustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var id = new CustomerId(customerId);
        return db.Customers
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CustomerInfo(
                customerId,
                c.Number,
                c.Kind.ToString(),
                c.Name,
                c.VatId,
                c.Email,
                c.BillingAddress.Street,
                c.BillingAddress.PostalCode,
                c.BillingAddress.City,
                c.BillingAddress.Country,
                c.Language,
                c.Status == CustomerStatus.Active))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
