using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using NexusDesk.Http;
using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Infrastructure.Auth;

namespace NexusDesk.Identity.Infrastructure.Endpoints;

/// <summary>HTTP surface of the Identity module. Endpoints only bind, delegate and map – no business rules.</summary>
public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth");

        // (Delegate) casts: handlers taking only HttpContext would otherwise bind as raw RequestDelegates.
        auth.MapGet("/antiforgery", (Delegate)IssueAntiforgeryToken).AllowAnonymous()
            .WithSummary("Issues the XSRF-TOKEN cookie. Call once when the app starts.");
        auth.MapPost("/register", RegisterAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithSummary("Creates an organization and its owner account, and signs in.");
        auth.MapPost("/login", LoginAsync).AllowAnonymous().RequireRateLimiting(RateLimitPolicies.Authentication)
            .WithSummary("Signs in with email and password.");
        auth.MapPost("/logout", (Delegate)LogoutAsync).AllowAnonymous()
            .WithSummary("Ends the session. Safe to call when not signed in.");
        auth.MapGet("/me", GetMeAsync)
            .WithSummary("The signed-in user and their current organization.");

        var tenant = api.MapGroup("/tenant").WithTags("Tenant");
        tenant.MapGet("/members", GetMembersAsync)
            .WithSummary("Members of the current organization.");
        tenant.MapGet("/company", GetCompanyAsync)
            .WithSummary("The organization's name and company details (address, tax and bank details for invoices).");
        tenant.MapPut("/company", UpdateCompanyAsync)
            .RequireAuthorization(AuthorizationPolicies.ManageOrganization)
            .WithSummary("Replaces the company details. Owners and admins only. Requires If-Match.");

        return api;
    }

    private static NoContent IssueAntiforgeryToken(HttpContext httpContext)
    {
        AntiforgeryTokens.Issue(httpContext);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Created<MeResponse>, ProblemHttpResult>> RegisterAsync(
        RegisterRequest request,
        RegisterTenantHandler handler,
        SessionManager sessions,
        IdentityQueries queries,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new RegisterTenantCommand(request.OrganizationName, request.DisplayName, request.Email, request.Password),
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        await sessions.SignInAsync(httpContext, result.Value);
        var me = await queries.GetMeAsync(cancellationToken)
            ?? throw new InvalidOperationException("The new session could not be read back.");
        return TypedResults.Created("/api/v1/auth/me", me);
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult>> LoginAsync(
        LoginRequest request,
        LoginHandler handler,
        SessionManager sessions,
        IdentityQueries queries,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new LoginCommand(request.Email, request.Password), cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        await sessions.SignInAsync(httpContext, result.Value);
        var me = await queries.GetMeAsync(cancellationToken)
            ?? throw new InvalidOperationException("The new session could not be read back.");
        return TypedResults.Ok(me);
    }

    private static async Task<NoContent> LogoutAsync(HttpContext httpContext)
    {
        await SessionManager.SignOutAsync(httpContext);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MeResponse>, UnauthorizedHttpResult>> GetMeAsync(
        IdentityQueries queries, CancellationToken cancellationToken)
    {
        var me = await queries.GetMeAsync(cancellationToken);
        return me is null ? TypedResults.Unauthorized() : TypedResults.Ok(me);
    }

    private static async Task<Ok<CompanyResponse>> GetCompanyAsync(
        IdentityQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var company = await queries.GetCompanyAsync(cancellationToken);
        EntityTags.Set(response, company.Version);
        return TypedResults.Ok(company);
    }

    private static async Task<Results<Ok<CompanyResponse>, ProblemHttpResult>> UpdateCompanyAsync(
        CompanyRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        UpdateCompanyHandler handler,
        IdentityQueries queries,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (EntityTags.ParseIfMatch(ifMatch) is not { } version)
        {
            return EntityTags.IfMatchRequired();
        }

        var result = await handler.HandleAsync(
            new UpdateCompanyCommand(
                request.Name, request.Street, request.PostalCode, request.City, request.Country, request.VatId,
                request.TaxNumber, request.Email, request.Phone, request.Iban, request.Bic, request.BankName,
                request.SmallBusiness ?? false),
            version,
            cancellationToken);
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        var company = await queries.GetCompanyAsync(cancellationToken);
        EntityTags.Set(response, company.Version);
        return TypedResults.Ok(company);
    }

    private static async Task<Ok<IReadOnlyList<MemberResponse>>> GetMembersAsync(
        IdentityQueries queries, CancellationToken cancellationToken) =>
        TypedResults.Ok(await queries.GetMembersAsync(cancellationToken));
}
