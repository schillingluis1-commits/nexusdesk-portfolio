using NexusDesk.Billing.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Core.Application;

public interface IInvoiceRepository
{
    /// <summary>
    /// Loads an invoice with its lines and payments for a change. When <paramref name="expectedVersion"/> is given,
    /// fails with <see cref="BillingErrors.InvoiceModified"/> if the stored version differs, and makes the following
    /// save fail the same way if someone else saves first.
    /// </summary>
    Task<Result<Invoice>> GetForUpdateAsync(InvoiceId id, uint? expectedVersion, CancellationToken cancellationToken);

    void Add(Invoice invoice);

    void Remove(Invoice invoice);
}

/// <summary>
/// Gap-free invoice numbers (D11). Must be called inside <see cref="IBillingUnitOfWork.ExecuteInTransactionAsync{TResult}"/>:
/// the reserved number is locked until the transaction ends and given back if it rolls back, so every number is used
/// exactly once and in order, also under concurrent issuing.
/// </summary>
public interface IInvoiceNumbers
{
    Task<string> NextAsync(TenantId tenantId, int year, CancellationToken cancellationToken);
}

public interface IBillingUnitOfWork
{
    /// <summary>Runs <paramref name="work"/> in one database transaction; commits only if it returns success.</summary>
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<CancellationToken, Task<TResult>> work, CancellationToken cancellationToken)
        where TResult : Result;

    /// <summary>Saves all changes; fails with <see cref="BillingErrors.InvoiceModified"/> on a concurrent update.</summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}
