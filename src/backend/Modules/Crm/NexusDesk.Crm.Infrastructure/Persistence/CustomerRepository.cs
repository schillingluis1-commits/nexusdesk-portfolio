using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusDesk.Crm.Core.Application;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Infrastructure.Persistence;

internal sealed class CustomerRepository(CrmDbContext db) : ICustomerRepository
{
    public async Task<Result<Customer>> GetForUpdateAsync(CustomerId id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var customer = await db.Customers
            .Include(c => c.Contacts)
            .SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (customer is null)
        {
            return CrmErrors.CustomerNotFound;
        }

        if (expectedVersion is { } expected)
        {
            var version = db.Entry(customer).Property<uint>(CrmDbContext.Version);
            if (version.CurrentValue != expected)
            {
                return CrmErrors.CustomerModified;
            }

            // The UPDATE then includes "WHERE xmin = expected": a save that races with another one fails.
            version.OriginalValue = expected;
        }

        return customer;
    }

    public void Add(Customer customer) => db.Customers.Add(customer);
}

/// <summary>
/// One atomic statement per number: concurrent creates in the same tenant can't get the same number.
/// Runs outside the save transaction, so a failed create leaves a gap (fine for customer numbers,
/// unlike invoice numbers).
/// </summary>
internal sealed class CustomerNumbers(CrmDbContext db) : ICustomerNumbers
{
    public async Task<string> NextAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        var tenant = tenantId.Value;
        var values = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO crm.customer_number_counters AS c (tenant_id, next_value) VALUES ({tenant}, 2)
                ON CONFLICT (tenant_id) DO UPDATE SET next_value = c.next_value + 1
                RETURNING c.next_value - 1 AS "Value"
                """)
            .ToListAsync(cancellationToken);

        return string.Create(CultureInfo.InvariantCulture, $"C-{values.Single():D5}");
    }
}

internal sealed class CrmUnitOfWork(CrmDbContext db) : ICrmUnitOfWork
{
    public async Task<Result> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return CrmErrors.CustomerModified;
        }
    }
}
