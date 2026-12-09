using Microsoft.EntityFrameworkCore;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Billing.Infrastructure.Persistence;
using NexusDesk.Http;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Infrastructure.Endpoints;

/// <summary>Read side of the Billing module: projects straight into DTOs, tenant query filters apply.</summary>
internal sealed class BillingQueries(BillingDbContext db)
{
    /// <summary>
    /// Invoices, newest first (keyset pagination on the time-ordered id). status: all (default), draft,
    /// open (issued, not fully paid), paid, cancelled (cancelled invoices and cancellation invoices).
    /// </summary>
    public async Task<Result<InvoiceListResponse>> ListAsync(
        string? search, string? status, string? cursor, int? limit, CancellationToken cancellationToken)
    {
        var query = db.Invoices.AsNoTracking();

        switch (status?.Trim().ToUpperInvariant())
        {
            case null or "" or "ALL":
                break;
            case "DRAFT":
                query = query.Where(i => i.Status == InvoiceStatus.Draft);
                break;
            case "OPEN":
                query = query.Where(i => i.Kind == InvoiceKind.Invoice
                    && (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartiallyPaid));
                break;
            case "PAID":
                query = query.Where(i => i.Status == InvoiceStatus.Paid);
                break;
            case "CANCELLED":
                query = query.Where(i => i.Status == InvoiceStatus.Cancelled || i.Kind == InvoiceKind.Cancellation);
                break;
            default:
                return BillingErrors.StatusFilterInvalid;
        }

        if (ListQueries.ContainsPattern(search) is { } pattern)
        {
            query = query.Where(i => EF.Functions.Like(EF.Property<string>(i, BillingDbContext.SearchText), pattern, "\\"));
        }

        if (cursor is not null)
        {
            if (ListQueries.DecodeCursor<Cursor>(cursor) is not { } after || after.Id == Guid.Empty)
            {
                return BillingErrors.CursorInvalid;
            }

            var afterId = new InvoiceId(after.Id);
            query = query.Where(i => i.Id < afterId);
        }

        var pageSize = ListQueries.PageSize(limit);
        var rows = await query
            .OrderByDescending(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.Kind,
                i.Number,
                i.Status,
                i.Recipient.Name,
                i.Recipient.CustomerNumber,
                i.IssueDate,
                i.DueDate,
                i.TotalGross,
                i.AmountPaid,
                i.Currency,
            })
            .Take(pageSize + 1)
            .ToListAsync(cancellationToken);

        var page = rows.Take(pageSize).ToList();
        var nextCursor = rows.Count > pageSize ? ListQueries.EncodeCursor(new Cursor(page[^1].Id.Value)) : null;

        var items = page
            .Select(r => new InvoiceSummaryResponse(
                r.Id.Value, r.Kind.ToString(), r.Number, r.Status.ToString(), r.Name, r.CustomerNumber, r.IssueDate, r.DueDate,
                r.TotalGross, AmountDue(r.Kind, r.Status, r.TotalGross, r.AmountPaid), r.Currency))
            .ToList();

        return new InvoiceListResponse(items, nextCursor);
    }

    /// <summary>One invoice with lines, payments and linked (cancelled/cancellation) invoices, in a single query.</summary>
    public async Task<InvoiceDetailResponse?> GetAsync(InvoiceId id, CancellationToken cancellationToken)
    {
        var row = await db.Invoices
            .AsNoTracking()
            .Where(i => i.Id == id)
            .Select(i => new
            {
                Invoice = i,
                Version = EF.Property<uint>(i, BillingDbContext.Version),
                Lines = i.Lines.OrderBy(l => l.Position).ToList(),
                Payments = i.Payments.OrderBy(p => p.PaidOn).ThenBy(p => p.RecordedAt).ToList(),
                CancelsNumber = db.Invoices.Where(o => o.Id == i.CancelsInvoiceId).Select(o => o.Number).FirstOrDefault(),
                CancelledByNumber = db.Invoices.Where(o => o.Id == i.CancelledByInvoiceId).Select(o => o.Number).FirstOrDefault(),
            })
            .AsSplitQuery()
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var invoice = row.Invoice;
        var recipient = invoice.Recipient;
        var issuer = invoice.Issuer;
        return new InvoiceDetailResponse(
            invoice.Id.Value,
            invoice.Kind.ToString(),
            invoice.Number,
            invoice.Status.ToString(),
            invoice.Currency,
            invoice.CustomerId,
            new RecipientDto(
                recipient.CustomerNumber, recipient.Name, recipient.VatId, recipient.Street, recipient.PostalCode, recipient.City, recipient.Country,
                recipient.Email),
            invoice.Status == InvoiceStatus.Draft
                ? null
                : new IssuerDto(issuer.Name, issuer.Street, issuer.PostalCode, issuer.City, issuer.Country, issuer.VatId, issuer.TaxNumber,
                    issuer.Email, issuer.Phone, issuer.Iban, issuer.Bic, issuer.BankName, issuer.SmallBusiness),
            invoice.IssueDate,
            invoice.ServiceDate,
            invoice.ServiceEndDate,
            invoice.PaymentTermDays,
            invoice.DueDate,
            invoice.Notes,
            invoice.VatTreatment.ToString(),
            invoice.Language,
            invoice.BuyerReference,
            row.Lines
                .Select(l => new InvoiceLineResponse(l.Id.Value, l.Position, l.ProductId, l.Description, l.Quantity, l.Unit, l.UnitPrice, l.TaxRate, l.NetAmount))
                .ToList(),
            InvoiceTotals.TaxGroups(invoice.VatTreatment, row.Lines.Select(l => (l.NetAmount, l.TaxRate)))
                .Select(g => new TaxGroupResponse(g.Category, g.Rate, g.Net, g.Tax))
                .ToList(),
            invoice.TotalNet,
            invoice.TotalTax,
            invoice.TotalGross,
            invoice.AmountPaid,
            AmountDue(invoice.Kind, invoice.Status, invoice.TotalGross, invoice.AmountPaid),
            row.Payments.Select(p => new PaymentResponse(p.Id.Value, p.Amount, p.PaidOn, p.Method.ToString(), p.Reference)).ToList(),
            invoice.CancelsInvoiceId is { } cancels ? new InvoiceReference(cancels.Value, row.CancelsNumber) : null,
            invoice.CancelledByInvoiceId is { } cancelledBy ? new InvoiceReference(cancelledBy.Value, row.CancelledByNumber) : null,
            invoice.CreatedAt,
            invoice.UpdatedAt,
            row.Version);
    }

    private static decimal AmountDue(InvoiceKind kind, InvoiceStatus status, decimal totalGross, decimal amountPaid) =>
        kind == InvoiceKind.Invoice && status is InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid ? totalGross - amountPaid : 0m;

    private sealed record Cursor(Guid Id);
}
