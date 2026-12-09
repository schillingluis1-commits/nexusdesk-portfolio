using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Core.Application;

public interface IProductRepository
{
    /// <summary>
    /// Loads a product for a change. When <paramref name="expectedVersion"/> is given, fails with
    /// <see cref="CatalogErrors.ProductModified"/> if the stored version differs, and makes the
    /// following save fail the same way if someone else saves first.
    /// </summary>
    Task<Result<Product>> GetForUpdateAsync(ProductId id, uint? expectedVersion, CancellationToken cancellationToken);

    void Add(Product product);
}

public interface ICatalogUnitOfWork
{
    /// <summary>
    /// Saves all changes. Fails with <see cref="CatalogErrors.ProductModified"/> on a concurrent update and with
    /// <see cref="CatalogErrors.SkuTaken"/> when another product of the tenant has the SKU (the database decides,
    /// so two people saving the same SKU at the same moment can't both succeed).
    /// </summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}
