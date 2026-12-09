using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NexusDesk.Crm.Core.Domain;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Crm.Infrastructure.Persistence;

/// <summary>The CRM module's database context: schema "crm" with customers, contacts and number counters.</summary>
public sealed class CrmDbContext(DbContextOptions<CrmDbContext> options, ICurrentUser currentUser) : DbContext(options), IAuditedContext
{
    public const string Schema = "crm";

    private static readonly AuditMap Audited = new AuditMap()
        .Root<Customer>("Customer", c => c.Id.Value, c => $"{c.Number} {c.Name}")
        .Part<Contact>("Customer", "Contact", c => c.CustomerId.Value, c => c.Id.Value);

    /// <summary>Shadow property mapped to PostgreSQL's system column xmin: changes on every row update.</summary>
    internal const string Version = "Version";

    /// <summary>Generated column lower(name): sort key of the customer list (keyset pagination).</summary>
    internal const string SortName = "SortName";

    /// <summary>Generated column with everything the list search looks at, lower-cased, trigram-indexed.</summary>
    internal const string SearchText = "SearchText";

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Contact> Contacts => Set<Contact>();

    internal DbSet<CustomerNumberCounter> CustomerNumberCounters => Set<CustomerNumberCounter>();

    /// <summary>Changes to these entities go into the audit log (see NexusDesk.Persistence.Auditing).</summary>
    public AuditMap AuditMap => Audited;

    /// <summary>Tenant of the current request, evaluated per query (see IdentityModuleDbContext).</summary>
    private TenantId CurrentTenantId => currentUser.TenantId ?? default;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.MapAuditEntries(); // audit.entries, owned by the Audit module
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.Entity<Customer>(customer =>
        {
            customer.ToTable("customers", table =>
            {
                table.HasCheckConstraint("ck_customers_kind", "kind IN ('Company', 'Person')");
                table.HasCheckConstraint("ck_customers_status", "status IN ('Active', 'Archived')");
                table.HasCheckConstraint("ck_customers_language", "language IN ('de', 'en')");
            });
            customer.HasKey(c => c.Id);
            customer.Property(c => c.Id).ValueGeneratedNever();
            customer.Property(c => c.Number).HasMaxLength(20).IsRequired();
            customer.Property(c => c.Kind).HasConversion<string>().HasMaxLength(20);
            customer.Property(c => c.Name).HasMaxLength(CustomerDetails.NameMaxLength).IsRequired();
            customer.Property(c => c.VatId).HasMaxLength(CustomerDetails.VatIdMaxLength);
            customer.Property(c => c.Email).HasMaxLength(Customer.EmailMaxLength);
            customer.Property(c => c.Phone).HasMaxLength(CustomerDetails.PhoneMaxLength);
            customer.Property(c => c.Language).HasColumnType("char(2)").HasDefaultValue("de");
            customer.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            customer.ComplexProperty(c => c.BillingAddress, address =>
            {
                address.Property(a => a.Street).HasColumnName("billing_street").HasMaxLength(Address.StreetMaxLength);
                address.Property(a => a.PostalCode).HasColumnName("billing_postal_code").HasMaxLength(Address.PostalCodeMaxLength);
                address.Property(a => a.City).HasColumnName("billing_city").HasMaxLength(Address.CityMaxLength);
                address.Property(a => a.Country).HasColumnName("billing_country").HasColumnType("char(2)");
            });
            customer.Ignore(c => c.DomainEvents);

            // Optimistic concurrency without an extra column: xmin changes whenever the row is written.
            customer.Property<uint>(Version).IsRowVersion();

            customer.Property<string>(SortName).HasComputedColumnSql("lower(name)", stored: true);
            customer.Property<string>(SearchText)
                .HasComputedColumnSql("lower(name || ' ' || number || ' ' || coalesce(email, '') || ' ' || coalesce(billing_city, ''))", stored: true);

            customer.HasIndex(c => new { c.TenantId, c.Number }).IsUnique().HasDatabaseName("ux_customers_tenant_id_number");
            // Serves the default list order (name, then number) within a tenant.
            customer.HasIndex(nameof(Customer.TenantId), SortName, nameof(Customer.Number)).HasDatabaseName("ix_customers_list_order");
            // Serves "contains" search (ILIKE '%term%') on large tenants.
            customer.HasIndex(SearchText).HasMethod("gin").HasOperators("gin_trgm_ops");

            customer.HasMany(c => c.Contacts).WithOne().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Cascade);
            customer.Navigation(c => c.Contacts).UsePropertyAccessMode(PropertyAccessMode.Field);

            customer.HasQueryFilter(c => c.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Contact>(contact =>
        {
            contact.ToTable("contacts");
            contact.HasKey(c => c.Id);
            contact.Property(c => c.Id).ValueGeneratedNever();
            contact.Property(c => c.FirstName).HasMaxLength(ContactDetails.NameMaxLength);
            contact.Property(c => c.LastName).HasMaxLength(ContactDetails.NameMaxLength).IsRequired();
            contact.Property(c => c.Email).HasMaxLength(Customer.EmailMaxLength);
            contact.Property(c => c.Phone).HasMaxLength(ContactDetails.PhoneMaxLength);
            contact.Property(c => c.Position).HasMaxLength(ContactDetails.PositionMaxLength);
            contact.HasIndex(c => c.CustomerId);
            // "At most one primary contact per customer" is also enforced in the database: a deferred
            // exclusion constraint, added by hand in the migration (EF Core can't model it).

            contact.HasQueryFilter(c => c.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<CustomerNumberCounter>(counter =>
        {
            counter.ToTable("customer_number_counters");
            counter.HasKey(c => c.TenantId);
            counter.Property(c => c.TenantId).ValueGeneratedNever();
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<CustomerId>().HaveConversion<CustomerIdConverter>();
        configurationBuilder.Properties<ContactId>().HaveConversion<ContactIdConverter>();
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class CustomerIdConverter() : ValueConverter<CustomerId, Guid>(id => id.Value, value => new CustomerId(value));

    private sealed class ContactIdConverter() : ValueConverter<ContactId, Guid>(id => id.Value, value => new ContactId(value));
}

/// <summary>Next customer number per tenant. Only touched by <see cref="CustomerNumbers"/> via one atomic SQL statement.</summary>
internal sealed class CustomerNumberCounter
{
    public Guid TenantId { get; set; }

    public long NextValue { get; set; }
}
