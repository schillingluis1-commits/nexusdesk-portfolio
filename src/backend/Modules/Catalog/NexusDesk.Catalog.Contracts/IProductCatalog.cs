namespace NexusDesk.Catalog.Contracts;

/// <summary>A product as an invoice line template. <c>UnitPrice</c> is net; <c>Unit</c> a UN/ECE Rec. 20 code.</summary>
public sealed record ProductInfo(
    Guid Id,
    string Sku,
    string Name,
    string? Description,
    string Unit,
    decimal UnitPrice,
    string Currency,
    decimal TaxRate,
    bool IsActive);

/// <summary>Read access to the products of the current organization.</summary>
public interface IProductCatalog
{
    /// <summary>The product, or null if it doesn't exist in the current organization.</summary>
    Task<ProductInfo?> FindAsync(Guid productId, CancellationToken cancellationToken);
}
