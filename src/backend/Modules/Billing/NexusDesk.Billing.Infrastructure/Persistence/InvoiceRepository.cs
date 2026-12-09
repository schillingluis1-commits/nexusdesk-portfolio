using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NexusDesk.Billing.Core.Application;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Infrastructure.Persistence;

internal sealed class InvoiceRepository(BillingDbContext db) : IInvoiceRepository
{
    public async Task<Result<Invoice>> GetForUpdateAsync(InvoiceId id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var invoice = await db.Invoices
            .Include(i => i.Lines)
            .Include(i => i.Payments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (invoice is null)
        {
            return BillingErrors.InvoiceNotFound;
        }

        if (expectedVersion is { } expected)
        {
            var version = db.Entry(invoice).Property<uint>(BillingDbContext.Version);
            if (version.CurrentValue != expected)
            {
                return BillingErrors.InvoiceModified;
            }

            // The UPDATE then includes "WHERE xmin = expected": a save that races with another one fails.
            version.OriginalValue = expected;
        }

        return invoice;
    }

    public void Add(Invoice invoice) => db.Invoices.Add(invoice);

    public void Remove(Invoice invoice) => db.Invoices.Remove(invoice);
}

/// <summary>
/// Gap-free numbers per tenant and year: "RE-2026-00001", "RE-2026-00002", …
/// One atomic upsert that also locks the counter row until the surrounding transaction ends. Concurrent issuers
/// therefore wait for each other, and a rolled-back transaction gives its number back (unlike a PostgreSQL sequence).
/// </summary>
internal sealed class InvoiceNumbers(BillingDbContext db) : IInvoiceNumbers
{
    public async Task<string> NextAsync(TenantId tenantId, int year, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Invoice numbers must be reserved inside a transaction, or numbers could be lost.");
        }

        var tenant = tenantId.Value;
        var values = await db.Database
            .SqlQuery<int>($"""
                INSERT INTO billing.invoice_number_sequences AS s (tenant_id, year, next_value) VALUES ({tenant}, {year}, 2)
                ON CONFLICT (tenant_id, year) DO UPDATE SET next_value = s.next_value + 1
                RETURNING s.next_value - 1 AS "Value"
                """)
            .ToListAsync(cancellationToken);

        return string.Create(CultureInfo.InvariantCulture, $"RE-{year}-{values.Single():D5}");
    }
}

internal sealed class BillingUnitOfWork(BillingDbContext db) : IBillingUnitOfWork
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
            return BillingErrors.InvoiceModified;
        }
    }
}
