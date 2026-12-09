using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using NexusDesk.Crm.Core.Application;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Infrastructure.Endpoints;

/// <summary>
/// HTTP surface of the CRM module. Endpoints only bind, delegate and map – no business rules.
/// Every change answers with the full customer and its new ETag, so clients never need a second request.
/// </summary>
public static class CrmEndpoints
{
    public static IEndpointRouteBuilder MapCrmEndpoints(this IEndpointRouteBuilder api)
    {
        var customers = api.MapGroup("/customers").WithTags("Customers");

        customers.MapGet("/", ListAsync)
            .WithSummary("Lists customers by name, one page at a time. status: active (default), archived or all.");
        customers.MapPost("/", CreateAsync)
            .WithSummary("Creates a customer. The customer number is assigned automatically.");
        customers.MapGet("/{id:guid}", GetAsync)
            .WithSummary("A customer with its contacts. The ETag header carries the version.");
        customers.MapPut("/{id:guid}", UpdateAsync)
            .WithSummary("Replaces the customer's master data. Requires If-Match.");
        customers.MapPost("/{id:guid}/archive", ArchiveAsync)
            .WithSummary("Archives the customer. Archived customers are read-only.");
        customers.MapPost("/{id:guid}/reactivate", ReactivateAsync)
            .WithSummary("Makes an archived customer active again.");
        customers.MapPost("/{id:guid}/contacts", AddContactAsync)
            .WithSummary("Adds a contact person.");
        customers.MapPut("/{id:guid}/contacts/{contactId:guid}", UpdateContactAsync)
            .WithSummary("Replaces a contact person's data.");
        customers.MapDelete("/{id:guid}/contacts/{contactId:guid}", RemoveContactAsync)
            .WithSummary("Removes a contact person.");

        return api;
    }

    private static async Task<Results<Ok<CustomerListResponse>, ProblemHttpResult>> ListAsync(
        CrmQueries queries,
        CancellationToken cancellationToken,
        string? search = null,
        string? status = null,
        string? cursor = null,
        int? limit = null)
    {
        var page = await queries.ListAsync(search, status, cursor, limit, cancellationToken);
        return page.IsSuccess ? TypedResults.Ok(page.Value) : page.Error!.ToProblem();
    }

    private static async Task<Results<Created<CustomerDetailResponse>, ProblemHttpResult>> CreateAsync(
        CustomerRequest request, CustomerCommands commands, CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var created = await commands.CreateAsync(ToInput(request), cancellationToken);
        if (created.IsFailure)
        {
            return created.Error!.ToProblem();
        }

        var customer = await ReadBackAsync(queries, created.Value, response, cancellationToken);
        return TypedResults.Created($"/api/v1/customers/{customer.Id}", customer);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> GetAsync(
        Guid id, CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var customer = await queries.GetAsync(new CustomerId(id), cancellationToken);
        if (customer is null)
        {
            return CrmErrors.CustomerNotFound.ToProblem();
        }

        EntityTags.Set(response, customer.Version);
        return TypedResults.Ok(customer);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> UpdateAsync(
        Guid id,
        CustomerRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CustomerCommands commands,
        CrmQueries queries,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        // Replacing all master data blindly could silently undo a colleague's edit, so a version is mandatory here.
        if (EntityTags.ParseIfMatch(ifMatch) is not { } version)
        {
            return EntityTags.IfMatchRequired();
        }

        var result = await commands.UpdateAsync(new CustomerId(id), version, ToInput(request), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> ArchiveAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, CustomerCommands commands, CrmQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.ArchiveAsync(new CustomerId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> ReactivateAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, CustomerCommands commands, CrmQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.ReactivateAsync(new CustomerId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Created<CustomerDetailResponse>, ProblemHttpResult>> AddContactAsync(
        Guid id, ContactRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, CustomerCommands commands,
        CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var added = await commands.AddContactAsync(new CustomerId(id), EntityTags.ParseIfMatch(ifMatch), ToInput(request), cancellationToken);
        if (added.IsFailure)
        {
            return added.Error!.ToProblem();
        }

        var customer = await ReadBackAsync(queries, new CustomerId(id), response, cancellationToken);
        return TypedResults.Created($"/api/v1/customers/{id}", customer);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> UpdateContactAsync(
        Guid id, Guid contactId, ContactRequest request, [FromHeader(Name = "If-Match")] string? ifMatch,
        CustomerCommands commands, CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.UpdateContactAsync(
            new CustomerId(id), new ContactId(contactId), EntityTags.ParseIfMatch(ifMatch), ToInput(request), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> RemoveContactAsync(
        Guid id, Guid contactId, [FromHeader(Name = "If-Match")] string? ifMatch, CustomerCommands commands,
        CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.RemoveContactAsync(
            new CustomerId(id), new ContactId(contactId), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<CustomerDetailResponse>, ProblemHttpResult>> RespondAsync(
        Result result, Guid id, CrmQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        return TypedResults.Ok(await ReadBackAsync(queries, new CustomerId(id), response, cancellationToken));
    }

    /// <summary>Reads the saved state (incl. the new version from the database) and sets the ETag.</summary>
    private static async Task<CustomerDetailResponse> ReadBackAsync(
        CrmQueries queries, CustomerId id, HttpResponse response, CancellationToken cancellationToken)
    {
        var customer = await queries.GetAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The saved customer could not be read back.");
        EntityTags.Set(response, customer.Version);
        return customer;
    }

    private static CustomerInput ToInput(CustomerRequest request) =>
        new(request.Kind, request.Name, request.VatId, request.Email, request.Phone,
            request.BillingAddress?.Street, request.BillingAddress?.PostalCode, request.BillingAddress?.City, request.BillingAddress?.Country,
            request.Language);

    private static ContactInput ToInput(ContactRequest request) =>
        new(request.FirstName, request.LastName, request.Email, request.Phone, request.Position, request.IsPrimary);
}
