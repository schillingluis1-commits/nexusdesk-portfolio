using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using NexusDesk.Catalog.Core.Application;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Infrastructure.Endpoints;

/// <summary>
/// HTTP surface of the Catalog module. Endpoints only bind, delegate and map – no business rules.
/// Every change answers with the full product and its new ETag, so clients never need a second request.
/// </summary>
public static class CatalogEndpoints
{
    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder api)
    {
        var products = api.MapGroup("/products").WithTags("Products");

        products.MapGet("/", ListAsync)
            .WithSummary("Lists products by name, one page at a time. status: active (default), archived or all.");
        products.MapPost("/", CreateAsync)
            .WithSummary("Creates a product. The SKU must be unique within the organization.");
        products.MapGet("/{id:guid}", GetAsync)
            .WithSummary("A product. The ETag header carries the version.");
        products.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Replaces the product's data. Requires If-Match.");
        products.MapPost("/{id:guid}/archive", ArchiveAsync)
            .WithSummary("Archives the product. Archived products are read-only.");
        products.MapPost("/{id:guid}/reactivate", ReactivateAsync)
            .WithSummary("Makes an archived product active again.");

        return api;
    }

    private static async Task<Results<Ok<ProductListResponse>, ProblemHttpResult>> ListAsync(
        CatalogQueries queries,
        CancellationToken cancellationToken,
        string? search = null,
        string? status = null,
        string? cursor = null,
        int? limit = null)
    {
        var page = await queries.ListAsync(search, status, cursor, limit, cancellationToken);
        return page.IsSuccess ? TypedResults.Ok(page.Value) : page.Error!.ToProblem();
    }

    private static async Task<Results<Created<ProductDetailResponse>, ProblemHttpResult>> CreateAsync(
        ProductRequest request, ProductCommands commands, CatalogQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var created = await commands.CreateAsync(ToInput(request), cancellationToken);
        if (created.IsFailure)
        {
            return created.Error!.ToProblem();
        }

        var product = await ReadBackAsync(queries, created.Value, response, cancellationToken);
        return TypedResults.Created($"/api/v1/products/{product.Id}", product);
    }

    private static async Task<Results<Ok<ProductDetailResponse>, ProblemHttpResult>> GetAsync(
        Guid id, CatalogQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var product = await queries.GetAsync(new ProductId(id), cancellationToken);
        if (product is null)
        {
            return CatalogErrors.ProductNotFound.ToProblem();
        }

        EntityTags.Set(response, product.Version);
        return TypedResults.Ok(product);
    }

    private static async Task<Results<Ok<ProductDetailResponse>, ProblemHttpResult>> UpdateAsync(
        Guid id,
        ProductRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        ProductCommands commands,
        CatalogQueries queries,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        // Replacing all data blindly could silently undo a colleague's edit (e.g. a price change), so a version is mandatory.
        if (EntityTags.ParseIfMatch(ifMatch) is not { } version)
        {
            return EntityTags.IfMatchRequired();
        }

        var result = await commands.UpdateAsync(new ProductId(id), version, ToInput(request), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<ProductDetailResponse>, ProblemHttpResult>> ArchiveAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, ProductCommands commands, CatalogQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.ArchiveAsync(new ProductId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<ProductDetailResponse>, ProblemHttpResult>> ReactivateAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, ProductCommands commands, CatalogQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.ReactivateAsync(new ProductId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<ProductDetailResponse>, ProblemHttpResult>> RespondAsync(
        Result result, Guid id, CatalogQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        return TypedResults.Ok(await ReadBackAsync(queries, new ProductId(id), response, cancellationToken));
    }

    /// <summary>Reads the saved state (incl. the new version from the database) and sets the ETag.</summary>
    private static async Task<ProductDetailResponse> ReadBackAsync(
        CatalogQueries queries, ProductId id, HttpResponse response, CancellationToken cancellationToken)
    {
        var product = await queries.GetAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The saved product could not be read back.");
        EntityTags.Set(response, product.Version);
        return product;
    }

    private static ProductInput ToInput(ProductRequest request) =>
        new(request.Sku, request.Name, request.Description, request.Unit, request.UnitPrice, request.Currency, request.TaxRate);
}
