using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using NexusDesk.Http;

namespace NexusDesk.Audit.Infrastructure.Endpoints;

/// <summary>HTTP surface of the Audit module: read-only, owners and admins only.</summary>
public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapGroup("/audit").WithTags("Audit")
            .RequireAuthorization(AuthorizationPolicies.ManageOrganization)
            .MapGet("/", ListAsync)
            .WithSummary("Who changed what, newest first. Optional filter: entityType (Customer, Product, Invoice, Company) and entityId. Owners and admins only.");

        return api;
    }

    private static async Task<Results<Ok<AuditLogResponse>, ProblemHttpResult>> ListAsync(
        AuditQueries queries,
        CancellationToken cancellationToken,
        string? entityType = null,
        Guid? entityId = null,
        string? cursor = null,
        int? limit = null)
    {
        var page = await queries.ListAsync(entityType, entityId, cursor, limit, cancellationToken);
        return page.IsSuccess ? TypedResults.Ok(page.Value) : page.Error!.ToProblem();
    }
}
