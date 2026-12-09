using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>
/// A customer (company or person) of a tenant. Aggregate root for its contacts.
/// Invariants: at most one primary contact; at most <see cref="MaxContacts"/> contacts;
/// archived customers can't be changed until they are reactivated.
/// Every change sets <see cref="UpdatedAt"/>, so the customer row itself is written and the
/// optimistic concurrency check covers the whole aggregate, contacts included.
/// </summary>
public sealed class Customer : AggregateRoot<CustomerId>
{
    public const int MaxContacts = 100;
    public const int EmailMaxLength = 256;

    private readonly List<Contact> _contacts = [];

    // Used by Create and by EF Core materialization.
    private Customer(CustomerId id, TenantId tenantId, string number, DateTimeOffset createdAt)
        : base(id)
    {
        TenantId = tenantId;
        Number = number;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Human-readable customer number, unique per tenant, e.g. "C-00042". Assigned once, never changed.</summary>
    public string Number { get; private set; }

    public CustomerKind Kind { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? VatId { get; private set; }

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>Language of the customer's invoices ("de" or "en").</summary>
    public string Language { get; private set; } = "de";

    public Address BillingAddress { get; private set; } = Address.Empty;

    public CustomerStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<Contact> Contacts => _contacts.AsReadOnly();

    public static Customer Create(TenantId tenantId, string number, CustomerDetails details, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);
        ArgumentNullException.ThrowIfNull(details);

        var customer = new Customer(CustomerId.New(), tenantId, number, now) { Status = CustomerStatus.Active };
        customer.Apply(details);
        return customer;
    }

    public Result Update(CustomerDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        return Change(now, () =>
        {
            Apply(details);
            return Result.Success();
        });
    }

    /// <summary>Archives the customer. Idempotent: archiving an archived customer changes nothing.</summary>
    public void Archive(DateTimeOffset now)
    {
        if (Status != CustomerStatus.Archived)
        {
            Status = CustomerStatus.Archived;
            UpdatedAt = now;
        }
    }

    /// <summary>Makes an archived customer active again. Idempotent.</summary>
    public void Reactivate(DateTimeOffset now)
    {
        if (Status != CustomerStatus.Active)
        {
            Status = CustomerStatus.Active;
            UpdatedAt = now;
        }
    }

    public Result<ContactId> AddContact(ContactDetails details, bool isPrimary, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);

        var id = ContactId.New();
        var result = Change(now, () =>
        {
            if (_contacts.Count >= MaxContacts)
            {
                return CrmErrors.ContactLimitReached;
            }

            if (isPrimary)
            {
                ClearPrimary();
            }

            _contacts.Add(new Contact(id, TenantId, Id, details, isPrimary));
            return Result.Success();
        });

        return result.IsSuccess ? id : result.Error!;
    }

    public Result UpdateContact(ContactId contactId, ContactDetails details, bool isPrimary, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        return Change(now, () =>
        {
            var contact = _contacts.Find(c => c.Id == contactId);
            if (contact is null)
            {
                return CrmErrors.ContactNotFound;
            }

            if (isPrimary && !contact.IsPrimary)
            {
                ClearPrimary();
            }

            contact.Apply(details);
            contact.SetPrimary(isPrimary);
            return Result.Success();
        });
    }

    public Result RemoveContact(ContactId contactId, DateTimeOffset now) =>
        Change(now, () =>
        {
            var contact = _contacts.Find(c => c.Id == contactId);
            if (contact is null)
            {
                return CrmErrors.ContactNotFound;
            }

            _contacts.Remove(contact);
            return Result.Success();
        });

    /// <summary>Runs a change on an active customer and records the time of the change.</summary>
    private Result Change(DateTimeOffset now, Func<Result> change)
    {
        if (Status == CustomerStatus.Archived)
        {
            return CrmErrors.CustomerArchived;
        }

        var result = change();
        if (result.IsSuccess)
        {
            UpdatedAt = now;
        }

        return result;
    }

    private void Apply(CustomerDetails details)
    {
        Kind = details.Kind;
        Name = details.Name;
        VatId = details.VatId;
        Email = details.Email;
        Phone = details.Phone;
        Language = details.Language;
        BillingAddress = details.BillingAddress;
    }

    private void ClearPrimary()
    {
        foreach (var contact in _contacts)
        {
            contact.SetPrimary(false);
        }
    }
}
