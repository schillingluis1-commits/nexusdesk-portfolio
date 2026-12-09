using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NexusDesk.Billing.Core.Domain;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Billing.Infrastructure.Persistence;

/// <summary>
/// The Billing module's database context: schema "billing" with invoices, lines, payments, number sequences and the
/// stored documents (PDF, XRechnung) of issued invoices.
/// </summary>
public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options, ICurrentUser currentUser) : DbContext(options), IAuditedContext
{
    public const string Schema = "billing";

    private static readonly AuditMap Audited = new AuditMap()
        .Root<Invoice>("Invoice", i => i.Id.Value, i => i.Number ?? "Draft")
        .Part<InvoiceLine>("Invoice", "Line", l => l.InvoiceId.Value, l => l.Id.Value)
        .Part<Payment>("Invoice", "Payment", p => p.InvoiceId.Value, p => p.Id.Value)
        .Part<StoredDocument>("Invoice", "Document", d => d.InvoiceId.Value, _ => null);

    /// <summary>Shadow property mapped to PostgreSQL's system column xmin: changes on every row update.</summary>
    internal const string Version = "Version";

    /// <summary>Generated column with everything the list search looks at, lower-cased, trigram-indexed.</summary>
    internal const string SearchText = "SearchText";

    // Money columns (D9). Amounts are rounded to cents by the domain; the extra places serve unit prices and quantities.
    private const int Precision = 19;
    private const int Scale = 4;

    public DbSet<Invoice> Invoices => Set<Invoice>();

    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();

    public DbSet<Payment> Payments => Set<Payment>();

    internal DbSet<InvoiceNumberSequence> InvoiceNumberSequences => Set<InvoiceNumberSequence>();

    internal DbSet<StoredDocument> Documents => Set<StoredDocument>();

    /// <summary>Changes to these entities go into the audit log (see NexusDesk.Persistence.Auditing).</summary>
    public AuditMap AuditMap => Audited;

    /// <summary>Tenant of the current request, evaluated per query (see IdentityModuleDbContext).</summary>
    private TenantId CurrentTenantId => currentUser.TenantId ?? default;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.MapAuditEntries(); // audit.entries, owned by the Audit module
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.Entity<Invoice>(invoice =>
        {
            invoice.ToTable("invoices", table =>
            {
                table.HasCheckConstraint("ck_invoices_kind", "kind IN ('Invoice', 'Cancellation')");
                table.HasCheckConstraint("ck_invoices_status", "status IN ('Draft', 'Issued', 'PartiallyPaid', 'Paid', 'Cancelled')");
                // Only drafts are without number; every issued document has one.
                table.HasCheckConstraint("ck_invoices_number", "(status = 'Draft') = (number IS NULL)");
                table.HasCheckConstraint("ck_invoices_payment_term_days", "payment_term_days BETWEEN 0 AND 365");
                table.HasCheckConstraint(
                    "ck_invoices_vat_treatment",
                    "vat_treatment IN ('Standard', 'SmallBusiness', 'ReverseCharge', 'IntraCommunitySupply', 'Export')");
                table.HasCheckConstraint("ck_invoices_language", "language IN ('de', 'en')");
            });
            invoice.HasKey(i => i.Id);
            invoice.Property(i => i.Id).ValueGeneratedNever();
            invoice.Property(i => i.Kind).HasConversion<string>().HasMaxLength(20);
            invoice.Property(i => i.Number).HasMaxLength(20);
            invoice.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            invoice.Property(i => i.Currency).HasColumnType("char(3)");
            invoice.Property(i => i.Notes).HasMaxLength(Invoice.NotesMaxLength);
            invoice.Property(i => i.VatTreatment).HasConversion<string>().HasMaxLength(30);
            invoice.Property(i => i.Language).HasColumnType("char(2)").HasDefaultValue("de");
            invoice.Property(i => i.BuyerReference).HasMaxLength(Invoice.ReferenceMaxLength);
            invoice.Property(i => i.TotalNet).HasPrecision(Precision, Scale);
            invoice.Property(i => i.TotalTax).HasPrecision(Precision, Scale);
            invoice.Property(i => i.TotalGross).HasPrecision(Precision, Scale);
            invoice.Property(i => i.AmountPaid).HasPrecision(Precision, Scale);
            invoice.Ignore(i => i.AmountDue);
            invoice.Ignore(i => i.DomainEvents);

            invoice.ComplexProperty(i => i.Recipient, recipient =>
            {
                recipient.Property(r => r.CustomerNumber).HasColumnName("recipient_customer_number").HasMaxLength(20);
                recipient.Property(r => r.Name).HasColumnName("recipient_name").HasMaxLength(200);
                recipient.Property(r => r.VatId).HasColumnName("recipient_vat_id").HasMaxLength(20);
                recipient.Property(r => r.Street).HasColumnName("recipient_street").HasMaxLength(200);
                recipient.Property(r => r.PostalCode).HasColumnName("recipient_postal_code").HasMaxLength(20);
                recipient.Property(r => r.City).HasColumnName("recipient_city").HasMaxLength(100);
                recipient.Property(r => r.Country).HasColumnName("recipient_country").HasColumnType("char(2)");
                recipient.Property(r => r.Email).HasColumnName("recipient_email").HasMaxLength(256);
            });
            invoice.ComplexProperty(i => i.Issuer, issuer =>
            {
                issuer.Property(r => r.Name).HasColumnName("issuer_name").HasMaxLength(200);
                issuer.Property(r => r.Street).HasColumnName("issuer_street").HasMaxLength(200);
                issuer.Property(r => r.PostalCode).HasColumnName("issuer_postal_code").HasMaxLength(20);
                issuer.Property(r => r.City).HasColumnName("issuer_city").HasMaxLength(100);
                issuer.Property(r => r.Country).HasColumnName("issuer_country").HasColumnType("char(2)");
                issuer.Property(r => r.VatId).HasColumnName("issuer_vat_id").HasMaxLength(20);
                issuer.Property(r => r.TaxNumber).HasColumnName("issuer_tax_number").HasMaxLength(30);
                issuer.Property(r => r.Email).HasColumnName("issuer_email").HasMaxLength(256);
                issuer.Property(r => r.Phone).HasColumnName("issuer_phone").HasMaxLength(50);
                issuer.Property(r => r.Iban).HasColumnName("issuer_iban").HasMaxLength(34);
                issuer.Property(r => r.Bic).HasColumnName("issuer_bic").HasMaxLength(11);
                issuer.Property(r => r.BankName).HasColumnName("issuer_bank_name").HasMaxLength(100);
                issuer.Property(r => r.SmallBusiness).HasColumnName("issuer_small_business");
            });

            // Optimistic concurrency without an extra column: xmin changes whenever the row is written.
            invoice.Property<uint>(Version).IsRowVersion();

            invoice.Property<string>(SearchText)
                .HasComputedColumnSql("lower(coalesce(number, '') || ' ' || recipient_name || ' ' || recipient_customer_number)", stored: true);

            invoice.HasIndex(i => new { i.TenantId, i.Number }).IsUnique().HasFilter("number IS NOT NULL")
                .HasDatabaseName("ux_invoices_tenant_id_number");
            // Serves the list (newest first; UUIDv7 ids sort by creation time) and its status filter.
            invoice.HasIndex(i => new { i.TenantId, i.Id }).HasDatabaseName("ix_invoices_list_order");
            invoice.HasIndex(i => new { i.TenantId, i.CustomerId }).HasDatabaseName("ix_invoices_tenant_id_customer_id");
            invoice.HasIndex(SearchText).HasMethod("gin").HasOperators("gin_trgm_ops");

            invoice.HasMany(i => i.Lines).WithOne().HasForeignKey(l => l.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            invoice.Navigation(i => i.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
            // Restrict, not cascade: an invoice with payments is issued and can't be deleted anyway.
            invoice.HasMany(i => i.Payments).WithOne().HasForeignKey(p => p.InvoiceId).OnDelete(DeleteBehavior.Restrict);
            invoice.Navigation(i => i.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);

            invoice.HasQueryFilter(i => i.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<InvoiceLine>(line =>
        {
            line.ToTable("invoice_lines", table => table.HasCheckConstraint("ck_invoice_lines_quantity", "quantity <> 0"));
            line.HasKey(l => l.Id);
            line.Property(l => l.Id).ValueGeneratedNever();
            line.Property(l => l.Description).HasMaxLength(LineDetails.DescriptionMaxLength).IsRequired();
            line.Property(l => l.Quantity).HasPrecision(Precision, Scale);
            line.Property(l => l.Unit).HasMaxLength(3);
            line.Property(l => l.UnitPrice).HasPrecision(Precision, Scale);
            line.Property(l => l.TaxRate).HasPrecision(5, 2);
            line.Property(l => l.NetAmount).HasPrecision(Precision, Scale);
            line.HasIndex(l => new { l.InvoiceId, l.Position });

            line.HasQueryFilter(l => l.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Payment>(payment =>
        {
            payment.ToTable("payments", table =>
            {
                table.HasCheckConstraint("ck_payments_amount", "amount > 0");
                table.HasCheckConstraint("ck_payments_method", "method IN ('BankTransfer', 'Cash', 'Card', 'Other')");
            });
            payment.HasKey(p => p.Id);
            payment.Property(p => p.Id).ValueGeneratedNever();
            payment.Property(p => p.Amount).HasPrecision(Precision, Scale);
            payment.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
            payment.Property(p => p.Reference).HasMaxLength(Invoice.ReferenceMaxLength);
            payment.HasIndex(p => p.InvoiceId);

            payment.HasQueryFilter(p => p.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<InvoiceNumberSequence>(sequence =>
        {
            sequence.ToTable("invoice_number_sequences");
            sequence.HasKey(s => new { s.TenantId, s.Year });
        });

        modelBuilder.Entity<StoredDocument>(document =>
        {
            document.ToTable("invoice_documents", table => table.HasCheckConstraint("ck_invoice_documents_kind", "kind IN ('pdf', 'xrechnung')"));
            document.HasKey(d => new { d.InvoiceId, d.Kind });
            document.Property(d => d.Kind).HasMaxLength(20);
            document.Property(d => d.ContentType).HasMaxLength(100);
            document.Property(d => d.FileName).HasMaxLength(100);
            document.Property(d => d.Sha256).HasColumnType("char(64)");
            // Issued invoices are never deleted, so neither are their documents.
            document.HasOne<Invoice>().WithMany().HasForeignKey(d => d.InvoiceId).OnDelete(DeleteBehavior.Restrict);

            document.HasQueryFilter(d => d.TenantId == CurrentTenantId);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<InvoiceId>().HaveConversion<InvoiceIdConverter>();
        configurationBuilder.Properties<InvoiceLineId>().HaveConversion<InvoiceLineIdConverter>();
        configurationBuilder.Properties<PaymentId>().HaveConversion<PaymentIdConverter>();
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class InvoiceIdConverter() : ValueConverter<InvoiceId, Guid>(id => id.Value, value => new InvoiceId(value));

    private sealed class InvoiceLineIdConverter() : ValueConverter<InvoiceLineId, Guid>(id => id.Value, value => new InvoiceLineId(value));

    private sealed class PaymentIdConverter() : ValueConverter<PaymentId, Guid>(id => id.Value, value => new PaymentId(value));
}

/// <summary>
/// A document of an issued invoice exactly as it was first handed out (GoBD: the original is kept unchanged, even
/// when the layout of new documents changes later). Written once, never updated.
/// </summary>
internal sealed class StoredDocument
{
    public const string Pdf = "pdf";
    public const string XRechnung = "xrechnung";

    public TenantId TenantId { get; set; }

    public InvoiceId InvoiceId { get; set; }

    /// <summary><see cref="Pdf"/> or <see cref="XRechnung"/>.</summary>
    public string Kind { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public byte[] Content { get; set; } = [];

    /// <summary>Hex SHA-256 of <see cref="Content"/>, to prove later that the document is unchanged.</summary>
    public string Sha256 { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Next invoice number per tenant and year. Only touched by <see cref="InvoiceNumbers"/>.</summary>
internal sealed class InvoiceNumberSequence
{
    public Guid TenantId { get; set; }

    public int Year { get; set; }

    public int NextValue { get; set; }
}
