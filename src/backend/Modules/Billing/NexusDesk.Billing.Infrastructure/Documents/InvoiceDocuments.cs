using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using NexusDesk.Billing.Core.Application;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Billing.Infrastructure.Persistence;
using NexusDesk.Identity.Contracts;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Results;
using Npgsql;

namespace NexusDesk.Billing.Infrastructure.Documents;

/// <summary>A file to hand out: bytes, MIME type and a download name.</summary>
internal sealed record DocumentFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// The documents of an invoice. An issued invoice's PDF (ZUGFeRD) and XRechnung are created on first request and
/// stored; every later request gets exactly the stored bytes (GoBD: the original stays unchanged). Drafts get a
/// preview PDF that is never stored.
/// </summary>
internal sealed class InvoiceDocuments(BillingDbContext db, ICompanyDirectory company, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public const string PdfContentType = "application/pdf";
    public const string XmlContentType = "application/xml";

    public async Task<Result<DocumentFile>> GetPdfAsync(InvoiceId id, CancellationToken cancellationToken)
    {
        var invoice = await LoadAsync(id, cancellationToken);
        if (invoice is null)
        {
            return BillingErrors.InvoiceNotFound;
        }

        if (invoice.Status == InvoiceStatus.Draft)
        {
            var issuer = Parties.ToIssuer(await company.GetCurrentAsync(cancellationToken));
            return new DocumentFile(InvoicePdf.Render(invoice, issuer, preceding: null), PdfContentType, "draft.pdf");
        }

        return await GetOrCreateAsync(invoice, StoredDocument.Pdf, PdfContentType, $"{invoice.Number}.pdf", async () =>
        {
            var preceding = await PrecedingAsync(invoice, cancellationToken);
            var pdf = InvoicePdf.Render(invoice, invoice.Issuer, preceding);
            var xml = CiiInvoiceWriter.Write(invoice, preceding, EInvoiceProfile.En16931);
            return ZugferdPdf.Combine(pdf, xml, invoice.UpdatedAt);
        }, cancellationToken);
    }

    public async Task<Result<DocumentFile>> GetXRechnungAsync(InvoiceId id, CancellationToken cancellationToken)
    {
        var invoice = await LoadAsync(id, cancellationToken);
        if (invoice is null)
        {
            return BillingErrors.InvoiceNotFound;
        }

        if (invoice.Status == InvoiceStatus.Draft)
        {
            return BillingErrors.DraftHasNoEInvoice;
        }

        var stored = await FindAsync(invoice.Id, StoredDocument.XRechnung, cancellationToken);
        if (stored is not null)
        {
            return stored;
        }

        var missing = CiiInvoiceWriter.MissingForXRechnung(invoice);
        if (missing.Count > 0)
        {
            return BillingErrors.XRechnungIncomplete(missing);
        }

        return await GetOrCreateAsync(invoice, StoredDocument.XRechnung, XmlContentType, $"{invoice.Number}.xml", async () =>
            CiiInvoiceWriter.Write(invoice, await PrecedingAsync(invoice, cancellationToken), EInvoiceProfile.XRechnung), cancellationToken);
    }

    private Task<Invoice?> LoadAsync(InvoiceId id, CancellationToken cancellationToken) =>
        db.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    private async Task<PrecedingInvoice?> PrecedingAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (invoice.CancelsInvoiceId is not { } cancelsId)
        {
            return null;
        }

        var original = await db.Invoices.AsNoTracking()
            .Where(i => i.Id == cancelsId)
            .Select(i => new { i.Number, i.IssueDate })
            .SingleAsync(cancellationToken);
        return new PrecedingInvoice(original.Number!, original.IssueDate!.Value);
    }

    private async Task<DocumentFile?> FindAsync(InvoiceId id, string kind, CancellationToken cancellationToken) =>
        await db.Documents.AsNoTracking()
            .Where(d => d.InvoiceId == id && d.Kind == kind)
            .Select(d => new DocumentFile(d.Content, d.ContentType, d.FileName))
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<Result<DocumentFile>> GetOrCreateAsync(
        Invoice invoice, string kind, string contentType, string fileName, Func<Task<byte[]>> create, CancellationToken cancellationToken)
    {
        if (await FindAsync(invoice.Id, kind, cancellationToken) is { } stored)
        {
            return stored;
        }

        var content = await create();
        db.Documents.Add(new StoredDocument
        {
            TenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session."),
            InvoiceId = invoice.Id,
            Kind = kind,
            ContentType = contentType,
            FileName = fileName,
            Content = content,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
            CreatedAt = timeProvider.GetUtcNow(),
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return new DocumentFile(content, contentType, fileName);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A parallel first request stored its version a moment earlier: that one is the original.
            db.ChangeTracker.Clear();
            return (await FindAsync(invoice.Id, kind, cancellationToken))!;
        }
    }
}
