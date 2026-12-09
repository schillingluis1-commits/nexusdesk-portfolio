using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NexusDesk.Catalog.Core.Domain;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Catalog.Infrastructure.Persistence;

/// <summary>The Catalog module's database context: schema "catalog" with products.</summary>
public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, ICurrentUser currentUser) : DbContext(options), IAuditedContext
{
    public const string Schema = "catalog";

    private static readonly AuditMap Audited = new AuditMap()
        .Root<Product>("Product", p => p.Id.Value, p => $"{p.Sku} {p.Name}");

    /// <summary>Name of the unique index on (tenant_id, sku); a violation means "SKU taken".</summary>
    internal const string SkuIndex = "ux_products_tenant_id_sku";

    /// <summary>Shadow property mapped to PostgreSQL's system column xmin: changes on every row update.</summary>
    internal const string Version = "Version";

    /// <summary>Generated column lower(name): sort key of the product list (keyset pagination).</summary>
    internal const string SortName = "SortName";

    /// <summary>Generated column with everything the list search looks at, lower-cased, trigram-indexed.</summary>
    internal const string SearchText = "SearchText";

    public DbSet<Product> Products => Set<Product>();

    /// <summary>Changes to these entities go into the audit log (see NexusDesk.Persistence.Auditing).</summary>
    public AuditMap AuditMap => Audited;

    /// <summary>Tenant of the current request, evaluated per query (see IdentityModuleDbContext).</summary>
    private TenantId CurrentTenantId => currentUser.TenantId ?? default;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.MapAuditEntries(); // audit.entries, owned by the Audit module
        modelBuilder.HasPostgresExtension("pg_trgm");

        var unitList = string.Join(", ", UnitCodes.All.Select(code => $"'{code}'"));

        modelBuilder.Entity<Product>(product =>
        {
            product.ToTable("products", table =>
            {
                table.HasCheckConstraint("ck_products_status", "status IN ('Active', 'Archived')");
                table.HasCheckConstraint("ck_products_unit", $"unit IN ({unitList})");
                table.HasCheckConstraint("ck_products_unit_price", "unit_price >= 0");
                table.HasCheckConstraint("ck_products_tax_rate", "tax_rate BETWEEN 0 AND 100");
            });
            product.HasKey(p => p.Id);
            product.Property(p => p.Id).ValueGeneratedNever();
            product.Property(p => p.Sku).HasMaxLength(ProductDetails.SkuMaxLength).IsRequired();
            product.Property(p => p.Name).HasMaxLength(ProductDetails.NameMaxLength).IsRequired();
            product.Property(p => p.Description).HasMaxLength(ProductDetails.DescriptionMaxLength);
            product.Property(p => p.Unit).HasMaxLength(3).IsRequired();
            product.ComplexProperty(p => p.UnitPrice, price =>
            {
                // Money: exact numeric, never floating point (D9).
                price.Property(m => m.Amount).HasColumnName("unit_price").HasPrecision(19, ProductDetails.UnitPriceDecimals);
                price.Property(m => m.Currency).HasColumnName("currency").HasColumnType("char(3)");
            });
            product.Property(p => p.TaxRate).HasPrecision(5, ProductDetails.TaxRateDecimals);
            product.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);
            product.Ignore(p => p.DomainEvents);

            // Optimistic concurrency without an extra column: xmin changes whenever the row is written.
            product.Property<uint>(Version).IsRowVersion();

            product.Property<string>(SortName).HasComputedColumnSql("lower(name)", stored: true);
            product.Property<string>(SearchText).HasComputedColumnSql("lower(sku || ' ' || name)", stored: true);

            // SKUs are stored upper-case, so a plain unique index is case-insensitive in effect.
            product.HasIndex(p => new { p.TenantId, p.Sku }).IsUnique().HasDatabaseName(SkuIndex);
            // Serves the default list order (name, then SKU) within a tenant.
            product.HasIndex(nameof(Product.TenantId), SortName, nameof(Product.Sku)).HasDatabaseName("ix_products_list_order");
            // Serves "contains" search (LIKE '%term%') on large catalogs.
            product.HasIndex(SearchText).HasMethod("gin").HasOperators("gin_trgm_ops");

            product.HasQueryFilter(p => p.TenantId == CurrentTenantId);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<ProductId>().HaveConversion<ProductIdConverter>();
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class ProductIdConverter() : ValueConverter<ProductId, Guid>(id => id.Value, value => new ProductId(value));
}
