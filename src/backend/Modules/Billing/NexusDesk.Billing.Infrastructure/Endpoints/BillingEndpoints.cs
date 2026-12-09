using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;
using NexusDesk.Billing.Core.Application;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Billing.Infrastructure.Documents;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Infrastructure.Endpoints;

/// <summary>
/// HTTP surface of the Billing module. Endpoints only bind, delegate and map – no business rules.
/// Every change answers with the full invoice and its new ETag. State changes are explicit actions
/// (issue, payments, cancel), never status updates.
/// </summary>
public static class BillingEndpoints
{
    public static IEndpointRouteBuilder MapBillingEndpoints(this IEndpointRouteBuilder api)
    {
        var invoices = api.MapGroup("/invoices").WithTags("Invoices");

        invoices.MapGet("/", ListAsync)
            .WithSummary("Lists invoices, newest first. status: all (default), draft, open, paid or cancelled.");
        invoices.MapPost("/", CreateAsync)
            .WithSummary("Starts a draft invoice for a customer.");
        invoices.MapGet("/{id:guid}", GetAsync)
            .WithSummary("An invoice with lines, taxes and payments. The ETag header carries the version.");
        invoices.MapPut("/{id:guid}", UpdateDraftAsync)
            .WithSummary("Replaces a draft's customer, service date(s), payment term and notes. Requires If-Match.");
        invoices.MapDelete("/{id:guid}", DeleteDraftAsync)
            .WithSummary("Deletes a draft. Issued invoices can't be deleted; cancel them.");
        invoices.MapPost("/{id:guid}/lines", AddLineAsync)
            .WithSummary("Adds a line to a draft, from a product or free.");
        invoices.MapPut("/{id:guid}/lines/{lineId:guid}", UpdateLineAsync)
            .WithSummary("Replaces a draft line.");
        invoices.MapDelete("/{id:guid}/lines/{lineId:guid}", RemoveLineAsync)
            .WithSummary("Removes a draft line.");
        invoices.MapPost("/{id:guid}/issue", IssueAsync)
            .WithSummary("Issues a draft: assigns the next invoice number and makes it final. Requires If-Match.");
        invoices.MapPost("/{id:guid}/payments", RecordPaymentAsync)
            .WithSummary("Records a payment for an issued invoice.");
        invoices.MapPost("/{id:guid}/cancel", CancelAsync)
            .WithSummary("Cancels an issued invoice without payments by issuing a cancellation invoice. Returns the cancelled invoice.");
        invoices.MapGet("/{id:guid}/pdf", GetPdfAsync)
            .RequireRateLimiting(RateLimitPolicies.Documents)
            .Produces(StatusCodes.Status200OK, contentType: InvoiceDocuments.PdfContentType)
            .WithSummary(
                "The invoice as PDF: for issued invoices the stored ZUGFeRD e-invoice (PDF/A-3 with EN 16931 XML), " +
                "for drafts an unsaved preview. download=true asks the browser to save it instead of showing it.");
        invoices.MapGet("/{id:guid}/xrechnung", GetXRechnungAsync)
            .RequireRateLimiting(RateLimitPolicies.Documents)
            .Produces(StatusCodes.Status200OK, contentType: InvoiceDocuments.XmlContentType)
            .WithSummary("The issued invoice as XRechnung 3.0 (CII XML), stored on first request. 409 for drafts or missing details.");

        return api;
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> GetPdfAsync(
        Guid id, InvoiceDocuments documents, HttpResponse response, CancellationToken cancellationToken, bool download = false)
    {
        var file = await documents.GetPdfAsync(new InvoiceId(id), cancellationToken);
        return file.IsSuccess ? FileResult(file.Value, download, response) : file.Error!.ToProblem();
    }

    private static async Task<Results<FileContentHttpResult, ProblemHttpResult>> GetXRechnungAsync(
        Guid id, InvoiceDocuments documents, HttpResponse response, CancellationToken cancellationToken)
    {
        var file = await documents.GetXRechnungAsync(new InvoiceId(id), cancellationToken);
        return file.IsSuccess ? FileResult(file.Value, download: true, response) : file.Error!.ToProblem();
    }

    /// <summary>Inline (shown in the browser) or as attachment (saved); either way named after the invoice number.</summary>
    private static FileContentHttpResult FileResult(DocumentFile file, bool download, HttpResponse response)
    {
        if (download)
        {
            return TypedResults.File(file.Content, file.ContentType, file.FileName);
        }

        response.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline") { FileNameStar = file.FileName }.ToString();
        return TypedResults.File(file.Content, file.ContentType);
    }

    private static async Task<Results<Ok<InvoiceListResponse>, ProblemHttpResult>> ListAsync(
        BillingQueries queries,
        CancellationToken cancellationToken,
        string? search = null,
        string? status = null,
        string? cursor = null,
        int? limit = null)
    {
        var page = await queries.ListAsync(search, status, cursor, limit, cancellationToken);
        return page.IsSuccess ? TypedResults.Ok(page.Value) : page.Error!.ToProblem();
    }

    private static async Task<Results<Created<InvoiceDetailResponse>, ProblemHttpResult>> CreateAsync(
        CreateInvoiceRequest request, InvoiceCommands commands, BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var created = await commands.CreateDraftAsync(request.CustomerId, cancellationToken);
        if (created.IsFailure)
        {
            return created.Error!.ToProblem();
        }

        var invoice = await ReadBackAsync(queries, created.Value, response, cancellationToken);
        return TypedResults.Created($"/api/v1/invoices/{invoice.Id}", invoice);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> GetAsync(
        Guid id, BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var invoice = await queries.GetAsync(new InvoiceId(id), cancellationToken);
        if (invoice is null)
        {
            return BillingErrors.InvoiceNotFound.ToProblem();
        }

        EntityTags.Set(response, invoice.Version);
        return TypedResults.Ok(invoice);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> UpdateDraftAsync(
        Guid id,
        InvoiceDraftRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        InvoiceCommands commands,
        BillingQueries queries,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        if (EntityTags.ParseIfMatch(ifMatch) is not { } version)
        {
            return EntityTags.IfMatchRequired();
        }

        var result = await commands.UpdateDraftAsync(
            new InvoiceId(id), version,
            new DraftInput(
                request.CustomerId, request.ServiceDate, request.ServiceEndDate, request.PaymentTermDays, request.Notes,
                request.VatTreatment, request.Language, request.BuyerReference),
            cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteDraftAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands, CancellationToken cancellationToken)
    {
        var result = await commands.DeleteDraftAsync(new InvoiceId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Error!.ToProblem();
    }

    private static async Task<Results<Created<InvoiceDetailResponse>, ProblemHttpResult>> AddLineAsync(
        Guid id, InvoiceLineRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands,
        BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var added = await commands.AddLineAsync(new InvoiceId(id), EntityTags.ParseIfMatch(ifMatch), ToInput(request), cancellationToken);
        if (added.IsFailure)
        {
            return added.Error!.ToProblem();
        }

        var invoice = await ReadBackAsync(queries, new InvoiceId(id), response, cancellationToken);
        return TypedResults.Created($"/api/v1/invoices/{id}", invoice);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> UpdateLineAsync(
        Guid id, Guid lineId, InvoiceLineRequest request, [FromHeader(Name = "If-Match")] string? ifMatch,
        InvoiceCommands commands, BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.UpdateLineAsync(
            new InvoiceId(id), new InvoiceLineId(lineId), EntityTags.ParseIfMatch(ifMatch), ToInput(request), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> RemoveLineAsync(
        Guid id, Guid lineId, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands,
        BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.RemoveLineAsync(new InvoiceId(id), new InvoiceLineId(lineId), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> IssueAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands, BillingQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        // Issuing is irreversible: it must be based on exactly the version the user reviewed.
        if (EntityTags.ParseIfMatch(ifMatch) is not { } version)
        {
            return EntityTags.IfMatchRequired();
        }

        var result = await commands.IssueAsync(new InvoiceId(id), version, cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> RecordPaymentAsync(
        Guid id, PaymentRequest request, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands,
        BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.RecordPaymentAsync(
            new InvoiceId(id), EntityTags.ParseIfMatch(ifMatch),
            new PaymentInput(request.Amount, request.PaidOn, request.Method, request.Reference), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> CancelAsync(
        Guid id, [FromHeader(Name = "If-Match")] string? ifMatch, InvoiceCommands commands, BillingQueries queries,
        HttpResponse response, CancellationToken cancellationToken)
    {
        var result = await commands.CancelAsync(new InvoiceId(id), EntityTags.ParseIfMatch(ifMatch), cancellationToken);
        return await RespondAsync(result, id, queries, response, cancellationToken);
    }

    private static async Task<Results<Ok<InvoiceDetailResponse>, ProblemHttpResult>> RespondAsync(
        Result result, Guid id, BillingQueries queries, HttpResponse response, CancellationToken cancellationToken)
    {
        if (result.IsFailure)
        {
            return result.Error!.ToProblem();
        }

        return TypedResults.Ok(await ReadBackAsync(queries, new InvoiceId(id), response, cancellationToken));
    }

    /// <summary>Reads the saved state (incl. the new version from the database) and sets the ETag.</summary>
    private static async Task<InvoiceDetailResponse> ReadBackAsync(
        BillingQueries queries, InvoiceId id, HttpResponse response, CancellationToken cancellationToken)
    {
        var invoice = await queries.GetAsync(id, cancellationToken)
            ?? throw new InvalidOperationException("The saved invoice could not be read back.");
        EntityTags.Set(response, invoice.Version);
        return invoice;
    }

    private static LineInput ToInput(InvoiceLineRequest request) =>
        new(request.ProductId, request.Description, request.Quantity, request.Unit, request.UnitPrice, request.TaxRate);
}
