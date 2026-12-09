using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Core.Application;

public sealed record ProductInput(
    string? Sku, string? Name, string? Description, string? Unit, decimal? UnitPrice, string? Currency, decimal? TaxRate);

/// <summary>
/// Write use cases of the Product aggregate (see CustomerCommands for the pattern):
/// validate input first, then load → change → save.
/// <c>expectedVersion</c> is the version the client last saw; null skips that check (actions that are safe to repeat).
/// </summary>
public sealed class ProductCommands(
    IProductRepository products,
    ICatalogUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public async Task<Result<ProductId>> CreateAsync(ProductInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        // Endpoints require a session with a tenant, so a missing tenant here is a bug, not a user error.
        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");
        var product = Product.Create(tenantId, details.Value, timeProvider.GetUtcNow());

        products.Add(product);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? product.Id : saved.Error!;
    }

    public Task<Result> UpdateAsync(ProductId id, uint expectedVersion, ProductInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        return details.IsFailure
            ? Task.FromResult<Result>(details.Error!)
            : ChangeAsync(id, expectedVersion, (product, now) => product.Update(details.Value, now), cancellationToken);
    }

    public Task<Result> ArchiveAsync(ProductId id, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (product, now) =>
        {
            product.Archive(now);
            return Result.Success();
        }, cancellationToken);

    public Task<Result> ReactivateAsync(ProductId id, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (product, now) =>
        {
            product.Reactivate(now);
            return Result.Success();
        }, cancellationToken);

    private async Task<Result> ChangeAsync(
        ProductId id, uint? expectedVersion, Func<Product, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        var product = await products.GetForUpdateAsync(id, expectedVersion, cancellationToken);
        if (product.IsFailure)
        {
            return product.Error!;
        }

        var changed = change(product.Value, timeProvider.GetUtcNow());
        return changed.IsFailure ? changed : await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static Result<ProductDetails> ToDetails(ProductInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ProductDetails.Create(input.Sku, input.Name, input.Description, input.Unit, input.UnitPrice, input.Currency, input.TaxRate);
    }
}
