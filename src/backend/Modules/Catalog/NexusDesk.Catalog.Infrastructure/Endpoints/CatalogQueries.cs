using Microsoft.EntityFrameworkCore;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.Catalog.Infrastructure.Persistence;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Infrastructure.Endpoints;

/// <summary>Read side of the Catalog module: projects straight into DTOs, tenant query filters apply.</summary>
internal sealed class CatalogQueries(CatalogDbContext db)
{
    /// <summary>Products ordered by name, one page at a time (keyset pagination, see CrmQueries).</summary>
    public async Task<Result<ProductListResponse>> ListAsync(
        string? search, string? status, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var query = db.Products.AsNoTracking();

        switch (ListQueries.ParseStatus(status))
        {
            case StatusFilter.Active:
                query = query.Where(p => p.Status == ProductStatus.Active);
                break;
            case StatusFilter.Archived:
                query = query.Where(p => p.Status == ProductStatus.Archived);
                break;
            case StatusFilter.All:
                break;
            default:
                return CatalogErrors.StatusFilterInvalid;
        }

        if (ListQueries.ContainsPattern(search) is { } pattern)
        {
            query = query.Where(p => EF.Functions.Like(EF.Property<string>(p, CatalogDbContext.SearchText), pattern, "\\"));
        }

        if (cursor is not null)
        {
            if (ListQueries.DecodeCursor<Cursor>(cursor) is not { Name: not null, Sku: not null } after)
            {
                return CatalogErrors.CursorInvalid;
            }

            // Translated to SQL "<" / ">" under the database collation, the same one ORDER BY uses below.
#pragma warning disable CA1309 // Ordinal overloads don't translate to SQL; .NET never evaluates this.
            query = query.Where(p =>
                string.Compare(EF.Property<string>(p, CatalogDbContext.SortName), after.Name) > 0
                || (EF.Property<string>(p, CatalogDbContext.SortName) == after.Name && string.Compare(p.Sku, after.Sku) > 0));
#pragma warning restore CA1309
        }

        var pageSize = ListQueries.PageSize(limit);
        var rows = await query
            .OrderBy(p => EF.Property<string>(p, CatalogDbContext.SortName))
            .ThenBy(p => p.Sku)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.Unit,
                p.UnitPrice.Amount,
                p.UnitPrice.Currency,
                p.TaxRate,
                p.Status,
                SortName = EF.Property<string>(p, CatalogDbContext.SortName),
            })
            .Take(pageSize + 1) // one extra row tells whether there is a next page
            .ToListAsync(cancellationToken);

        var page = rows.Take(pageSize).ToList();
        var nextCursor = rows.Count > pageSize ? ListQueries.EncodeCursor(new Cursor(page[^1].SortName, page[^1].Sku)) : null;

        var items = page
            .Select(r => new ProductSummaryResponse(r.Id.Value, r.Sku, r.Name, r.Unit, r.Amount, r.Currency, r.TaxRate, r.Status.ToString()))
            .ToList();

        return new ProductListResponse(items, nextCursor);
    }

    public async Task<ProductDetailResponse?> GetAsync(ProductId id, CancellationToken cancellationToken)
    {
        var row = await db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.Description,
                p.Unit,
                p.UnitPrice.Amount,
                p.UnitPrice.Currency,
                p.TaxRate,
                p.Status,
                p.CreatedAt,
                p.UpdatedAt,
                Version = EF.Property<uint>(p, CatalogDbContext.Version),
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new ProductDetailResponse(
                row.Id.Value, row.Sku, row.Name, row.Description, row.Unit, row.Amount, row.Currency, row.TaxRate,
                row.Status.ToString(), row.CreatedAt, row.UpdatedAt, row.Version);
    }

    private sealed record Cursor(string Name, string Sku);
}
