using Microsoft.EntityFrameworkCore;
using NexusDesk.Catalog.Contracts;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.Catalog.Infrastructure.Persistence;

namespace NexusDesk.Catalog.Infrastructure;

/// <summary>Catalog.Contracts for other modules. Tenant query filters apply: other tenants' products are never found.</summary>
internal sealed class ProductCatalog(CatalogDbContext db) : IProductCatalog
{
    public Task<ProductInfo?> FindAsync(Guid productId, CancellationToken cancellationToken)
    {
        var id = new ProductId(productId);
        return db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProductInfo(
                productId, p.Sku, p.Name, p.Description, p.Unit, p.UnitPrice.Amount, p.UnitPrice.Currency, p.TaxRate,
                p.Status == ProductStatus.Active))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
