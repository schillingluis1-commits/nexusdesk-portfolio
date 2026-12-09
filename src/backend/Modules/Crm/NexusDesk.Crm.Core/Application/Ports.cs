using NexusDesk.Crm.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Application;

public interface ICustomerRepository
{
    /// <summary>
    /// Loads a customer with its contacts for a change. When <paramref name="expectedVersion"/> is given,
    /// fails with <see cref="CrmErrors.CustomerModified"/> if the stored version differs, and makes the
    /// following save fail the same way if someone else saves first.
    /// </summary>
    Task<Result<Customer>> GetForUpdateAsync(CustomerId id, uint? expectedVersion, CancellationToken cancellationToken);

    void Add(Customer customer);
}

/// <summary>Hands out customer numbers, unique per tenant. Numbers may have gaps (a failed create uses one up).</summary>
public interface ICustomerNumbers
{
    Task<string> NextAsync(TenantId tenantId, CancellationToken cancellationToken);
}

public interface ICrmUnitOfWork
{
    /// <summary>Saves all changes; fails with <see cref="CrmErrors.CustomerModified"/> on a concurrent update.</summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}
