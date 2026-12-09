using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Core.Domain;

/// <summary>
/// Something a tenant sells: an article or a service, with a net unit price and a tax rate.
/// Invariant: archived products can't be changed until they are reactivated.
/// Invoices (Billing) copy what they need from a product, so changing a product never changes an issued invoice.
/// </summary>
public sealed class Product : AggregateRoot<ProductId>
{
    // Used by Create and by EF Core materialization.
    private Product(ProductId id, TenantId tenantId, DateTimeOffset createdAt)
        : base(id)
    {
        TenantId = tenantId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Stock keeping unit: the tenant's own article number, unique per tenant, upper-case.</summary>
    public string Sku { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>Optional longer text, e.g. for invoice lines.</summary>
    public string? Description { get; private set; }

    /// <summary>UN/ECE Rec. 20 unit code, see <see cref="UnitCodes"/>.</summary>
    public string Unit { get; private set; } = UnitCodes.Piece;

    /// <summary>Net price of one unit.</summary>
    public Money UnitPrice { get; private set; } = Money.Zero("EUR");

    /// <summary>Tax rate in percent, e.g. 19.00.</summary>
    public decimal TaxRate { get; private set; }

    public ProductStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Product Create(TenantId tenantId, ProductDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);

        var product = new Product(ProductId.New(), tenantId, now) { Status = ProductStatus.Active };
        product.Apply(details);
        return product;
    }

    public Result Update(ProductDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        if (Status == ProductStatus.Archived)
        {
            return CatalogErrors.ProductArchived;
        }

        Apply(details);
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Archives the product. Idempotent: archiving an archived product changes nothing.</summary>
    public void Archive(DateTimeOffset now)
    {
        if (Status != ProductStatus.Archived)
        {
            Status = ProductStatus.Archived;
            UpdatedAt = now;
        }
    }

    /// <summary>Makes an archived product active again. Idempotent.</summary>
    public void Reactivate(DateTimeOffset now)
    {
        if (Status != ProductStatus.Active)
        {
            Status = ProductStatus.Active;
            UpdatedAt = now;
        }
    }

    private void Apply(ProductDetails details)
    {
        Sku = details.Sku;
        Name = details.Name;
        Description = details.Description;
        Unit = details.Unit;
        UnitPrice = details.UnitPrice;
        TaxRate = details.TaxRate;
    }
}
