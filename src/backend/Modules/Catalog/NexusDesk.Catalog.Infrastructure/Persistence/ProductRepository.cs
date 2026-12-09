using Microsoft.EntityFrameworkCore;
using NexusDesk.Catalog.Core.Application;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Results;
using Npgsql;

namespace NexusDesk.Catalog.Infrastructure.Persistence;

internal sealed class ProductRepository(CatalogDbContext db) : IProductRepository
{
    public async Task<Result<Product>> GetForUpdateAsync(ProductId id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (product is null)
        {
            return CatalogErrors.ProductNotFound;
        }

        if (expectedVersion is { } expected)
        {
            var version = db.Entry(product).Property<uint>(CatalogDbContext.Version);
            if (version.CurrentValue != expected)
            {
                return CatalogErrors.ProductModified;
            }

            // The UPDATE then includes "WHERE xmin = expected": a save that races with another one fails.
            version.OriginalValue = expected;
        }

        return product;
    }

    public void Add(Product product) => db.Products.Add(product);
}

internal sealed class CatalogUnitOfWork(CatalogDbContext db) : ICatalogUnitOfWork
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
            return CatalogErrors.ProductModified;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: CatalogDbContext.SkuIndex,
        })
        {
            // No "does this SKU exist?" query before saving: the unique index is the only check that is
            // also correct when two people save the same SKU at the same moment, and it costs nothing extra.
            return CatalogErrors.SkuTaken;
        }
    }
}
