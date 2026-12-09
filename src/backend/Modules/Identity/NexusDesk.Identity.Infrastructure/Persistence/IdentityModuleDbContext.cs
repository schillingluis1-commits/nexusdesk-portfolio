using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.Persistence.Auditing;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Identity.Infrastructure.Persistence;

/// <summary>
/// The Identity module's database context: schema "identity". Holds the Identity user tables
/// (users only, no roles – roles are per tenant on <see cref="Membership"/>), tenants and memberships.
/// </summary>
public sealed class IdentityModuleDbContext(DbContextOptions<IdentityModuleDbContext> options, ICurrentUser currentUser)
    : IdentityUserContext<ApplicationUser, Guid>(options), IAuditedContext
{
    public const string Schema = "identity";

    /// <summary>
    /// Company settings and memberships go into the audit log. Never the user table: it holds password hashes.
    /// </summary>
    private static readonly AuditMap Audited = new AuditMap()
        .Root<Tenant>("Company", t => t.Id.Value, t => t.Name)
        .Part<Membership>("Company", "Member", m => m.TenantId.Value, m => m.UserId.Value);

    /// <summary>Shadow property mapped to PostgreSQL's system column xmin: changes on every row update.</summary>
    internal const string Version = "Version";

    public AuditMap AuditMap => Audited;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<Membership> Memberships => Set<Membership>();

    /// <summary>
    /// Tenant of the current request. Referenced from the query filters below: EF Core evaluates this
    /// per query (not once per model), so the cached model is shared safely across tenants.
    /// Anonymous requests get an empty id, which matches no rows.
    /// </summary>
    private TenantId CurrentTenantId => currentUser.TenantId ?? default;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema(Schema);
        builder.MapAuditEntries(); // audit.entries, owned by the Audit module

        builder.Entity<ApplicationUser>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
            // Rename Identity's default index names to the project convention.
            user.HasIndex(u => u.NormalizedEmail).HasDatabaseName("ix_users_normalized_email");
            user.HasIndex(u => u.NormalizedUserName).HasDatabaseName("ux_users_normalized_user_name").IsUnique();
        });
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        builder.Entity<Tenant>(tenant =>
        {
            tenant.ToTable("tenants");
            tenant.HasKey(t => t.Id);
            tenant.Property(t => t.Id).ValueGeneratedNever();
            tenant.Property(t => t.Name).HasMaxLength(Tenant.NameMaxLength).IsRequired();
            tenant.Property(t => t.Slug).HasMaxLength(TenantSlug.MaxLength).IsRequired();
            tenant.HasIndex(t => t.Slug).IsUnique();
            tenant.Property(t => t.DefaultCurrency).HasColumnType("char(3)").IsRequired();
            tenant.ComplexProperty(t => t.Company, company =>
            {
                company.Property(c => c.Street).HasColumnName("company_street").HasMaxLength(CompanyProfile.StreetMaxLength);
                company.Property(c => c.PostalCode).HasColumnName("company_postal_code").HasMaxLength(CompanyProfile.PostalCodeMaxLength);
                company.Property(c => c.City).HasColumnName("company_city").HasMaxLength(CompanyProfile.CityMaxLength);
                company.Property(c => c.Country).HasColumnName("company_country").HasColumnType("char(2)");
                company.Property(c => c.VatId).HasColumnName("company_vat_id").HasMaxLength(CompanyProfile.VatIdMaxLength);
                company.Property(c => c.TaxNumber).HasColumnName("company_tax_number").HasMaxLength(CompanyProfile.TaxNumberMaxLength);
                company.Property(c => c.Email).HasColumnName("company_email").HasMaxLength(CompanyProfile.EmailMaxLength);
                company.Property(c => c.Phone).HasColumnName("company_phone").HasMaxLength(CompanyProfile.PhoneMaxLength);
                company.Property(c => c.Iban).HasColumnName("company_iban").HasMaxLength(CompanyProfile.IbanMaxLength);
                company.Property(c => c.Bic).HasColumnName("company_bic").HasMaxLength(11);
                company.Property(c => c.BankName).HasColumnName("company_bank_name").HasMaxLength(CompanyProfile.BankNameMaxLength);
                company.Property(c => c.SmallBusiness).HasColumnName("company_small_business");
            });
            tenant.Property<uint>(Version).IsRowVersion();
            tenant.Ignore(t => t.DomainEvents);

            tenant.HasMany(t => t.Memberships).WithOne().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Cascade);
            tenant.Navigation(t => t.Memberships).UsePropertyAccessMode(PropertyAccessMode.Field);

            // Tenant isolation: a request only ever sees its own tenant.
            tenant.HasQueryFilter(t => t.Id == CurrentTenantId);
        });

        builder.Entity<Membership>(membership =>
        {
            membership.ToTable("memberships", table =>
                table.HasCheckConstraint("ck_memberships_role", "role IN ('Owner', 'Admin', 'Member')"));
            membership.HasKey(m => new { m.TenantId, m.UserId });
            membership.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
            membership.HasIndex(m => m.UserId); // login looks up memberships by user
            // FK memberships.user_id -> users.id exists in the database but is added by hand in the migration:
            // EF Core can't relate the typed UserId to Identity's Guid key.

            membership.HasQueryFilter(m => m.TenantId == CurrentTenantId);
        });
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<TenantId>().HaveConversion<TenantIdConverter>();
        configurationBuilder.Properties<UserId>().HaveConversion<UserIdConverter>();
    }

    private sealed class TenantIdConverter() : ValueConverter<TenantId, Guid>(id => id.Value, value => new TenantId(value));

    private sealed class UserIdConverter() : ValueConverter<UserId, Guid>(id => id.Value, value => new UserId(value));
}
