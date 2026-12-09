using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>A person to talk to at a customer. Part of the <see cref="Customer"/> aggregate: changed only through it.</summary>
public sealed class Contact : Entity<ContactId>
{
    // For EF Core materialization.
    private Contact(ContactId id, TenantId tenantId, CustomerId customerId)
        : base(id)
    {
        TenantId = tenantId;
        CustomerId = customerId;
    }

    internal Contact(ContactId id, TenantId tenantId, CustomerId customerId, ContactDetails details, bool isPrimary)
        : this(id, tenantId, customerId)
    {
        Apply(details);
        IsPrimary = isPrimary;
    }

    /// <summary>Duplicated from the customer so every tenant-owned row carries its tenant (query filters, future RLS).</summary>
    public TenantId TenantId { get; private set; }

    public CustomerId CustomerId { get; private set; }

    public string? FirstName { get; private set; }

    public string LastName { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public string? Position { get; private set; }

    /// <summary>The main contact person. At most one per customer.</summary>
    public bool IsPrimary { get; private set; }

    internal void Apply(ContactDetails details)
    {
        FirstName = details.FirstName;
        LastName = details.LastName;
        Email = details.Email;
        Phone = details.Phone;
        Position = details.Position;
    }

    internal void SetPrimary(bool isPrimary) => IsPrimary = isPrimary;
}
