namespace NexusDesk.Catalog.Infrastructure.Endpoints;

// HTTP request/response DTOs of the Catalog module. Domain types never cross the API boundary.
// Prices are net (without tax); tax rates are percentages (19 means 19 %); units are UN/ECE Rec. 20 codes.

public sealed record ProductRequest(
    string? Sku, string? Name, string? Description, string? Unit, decimal? UnitPrice, string? Currency, decimal? TaxRate);

public sealed record ProductSummaryResponse(
    Guid Id, string Sku, string Name, string Unit, decimal UnitPrice, string Currency, decimal TaxRate, string Status);

/// <summary>One page of products. Pass <c>NextCursor</c> as <c>cursor</c> to get the next page; null means last page.</summary>
public sealed record ProductListResponse(IReadOnlyList<ProductSummaryResponse> Items, string? NextCursor);

/// <summary>A product. <c>Version</c> equals the ETag header; send it back in If-Match when changing it.</summary>
public sealed record ProductDetailResponse(
    Guid Id,
    string Sku,
    string Name,
    string? Description,
    string Unit,
    decimal UnitPrice,
    string Currency,
    decimal TaxRate,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);
