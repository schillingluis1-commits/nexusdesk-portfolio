using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Domain;

/// <summary>
/// An organization using NexusDesk. Aggregate root for its memberships.
/// Invariant: a tenant always has at least one <see cref="TenantRole.Owner"/>.
/// </summary>
public sealed class Tenant : AggregateRoot<TenantId>
{
    public const int NameMaxLength = 200;
    public const string DefaultCurrencyCode = "EUR";

    private readonly List<Membership> _memberships = [];

    private Tenant(TenantId id, string name, string slug, string defaultCurrency, DateTimeOffset createdAt)
        : base(id)
    {
        Name = name;
        Slug = slug;
        DefaultCurrency = defaultCurrency;
        CreatedAt = createdAt;
    }

    public string Name { get; private set; }

    /// <summary>URL-safe unique handle, e.g. "mueller-gmbh". Reserved for subdomains/links.</summary>
    public string Slug { get; private set; }

    public string DefaultCurrency { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Address, tax and bank details printed on invoices.</summary>
    public CompanyProfile Company { get; private set; } = CompanyProfile.Empty;

    public IReadOnlyCollection<Membership> Memberships => _memberships.AsReadOnly();

    /// <summary>Creates a tenant whose first member is its owner.</summary>
    public static Result<Tenant> Create(string? name, string slug, UserId owner, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);

        var nameCheck = ValidateName(name);
        if (nameCheck.IsFailure)
        {
            return nameCheck.Error!;
        }

        var tenant = new Tenant(TenantId.New(), name!.Trim(), slug, DefaultCurrencyCode, now);
        tenant._memberships.Add(new Membership(tenant.Id, owner, TenantRole.Owner, now));
        return tenant;
    }

    public static Result ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return IdentityErrors.OrganizationNameRequired;
        }

        return name.Trim().Length > NameMaxLength ? IdentityErrors.OrganizationNameTooLong : Result.Success();
    }

    /// <summary>Renames the organization and replaces its company details (used on invoices issued from now on).</summary>
    public Result UpdateCompany(string? name, CompanyProfile company)
    {
        ArgumentNullException.ThrowIfNull(company);

        var nameCheck = ValidateName(name);
        if (nameCheck.IsFailure)
        {
            return nameCheck;
        }

        Name = name!.Trim();
        Company = company;
        return Result.Success();
    }

    public TenantRole? RoleOf(UserId userId) => _memberships.Find(m => m.UserId == userId)?.Role;

    public Result AddMember(UserId userId, TenantRole role, DateTimeOffset now)
    {
        if (RoleOf(userId) is not null)
        {
            return IdentityErrors.AlreadyMember;
        }

        _memberships.Add(new Membership(Id, userId, role, now));
        return Result.Success();
    }

    public Result ChangeRole(UserId userId, TenantRole role)
    {
        var membership = _memberships.Find(m => m.UserId == userId);
        if (membership is null)
        {
            return IdentityErrors.NotAMember;
        }

        if (membership.Role == TenantRole.Owner && role != TenantRole.Owner && IsLastOwner(userId))
        {
            return IdentityErrors.LastOwner;
        }

        membership.ChangeRole(role);
        return Result.Success();
    }

    public Result RemoveMember(UserId userId)
    {
        var membership = _memberships.Find(m => m.UserId == userId);
        if (membership is null)
        {
            return IdentityErrors.NotAMember;
        }

        if (membership.Role == TenantRole.Owner && IsLastOwner(userId))
        {
            return IdentityErrors.LastOwner;
        }

        _memberships.Remove(membership);
        return Result.Success();
    }

    private bool IsLastOwner(UserId userId) =>
        !_memberships.Exists(m => m.Role == TenantRole.Owner && m.UserId != userId);
}
