using NexusDesk.Crm.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Application;

public sealed record CustomerInput(
    string? Kind, string? Name, string? VatId, string? Email, string? Phone,
    string? Street, string? PostalCode, string? City, string? Country, string? Language = null);

public sealed record ContactInput(string? FirstName, string? LastName, string? Email, string? Phone, string? Position, bool IsPrimary);

/// <summary>
/// Write use cases of the Customer aggregate: one class per aggregate, one method per use case.
/// Every method validates input first (no database work for bad input), then load → change → save.
/// <c>expectedVersion</c> is the version the client last saw; null skips that check (actions that are safe to repeat).
/// </summary>
public sealed class CustomerCommands(
    ICustomerRepository customers,
    ICustomerNumbers numbers,
    ICrmUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public async Task<Result<CustomerId>> CreateAsync(CustomerInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        // Endpoints require a session with a tenant, so a missing tenant here is a bug, not a user error.
        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");
        var number = await numbers.NextAsync(tenantId, cancellationToken);
        var customer = Customer.Create(tenantId, number, details.Value, timeProvider.GetUtcNow());

        customers.Add(customer);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? customer.Id : saved.Error!;
    }

    public Task<Result> UpdateAsync(CustomerId id, uint expectedVersion, CustomerInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        return details.IsFailure
            ? Task.FromResult<Result>(details.Error!)
            : ChangeAsync(id, expectedVersion, (customer, now) => customer.Update(details.Value, now), cancellationToken);
    }

    public Task<Result> ArchiveAsync(CustomerId id, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (customer, now) =>
        {
            customer.Archive(now);
            return Result.Success();
        }, cancellationToken);

    public Task<Result> ReactivateAsync(CustomerId id, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (customer, now) =>
        {
            customer.Reactivate(now);
            return Result.Success();
        }, cancellationToken);

    public async Task<Result<ContactId>> AddContactAsync(
        CustomerId id, uint? expectedVersion, ContactInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        ContactId contactId = default;
        var result = await ChangeAsync(id, expectedVersion, (customer, now) =>
        {
            var added = customer.AddContact(details.Value, input.IsPrimary, now);
            if (added.IsFailure)
            {
                return added.Error!;
            }

            contactId = added.Value;
            return Result.Success();
        }, cancellationToken);

        return result.IsSuccess ? contactId : result.Error!;
    }

    public Task<Result> UpdateContactAsync(
        CustomerId id, ContactId contactId, uint? expectedVersion, ContactInput input, CancellationToken cancellationToken)
    {
        var details = ToDetails(input);
        return details.IsFailure
            ? Task.FromResult<Result>(details.Error!)
            : ChangeAsync(id, expectedVersion, (customer, now) => customer.UpdateContact(contactId, details.Value, input.IsPrimary, now), cancellationToken);
    }

    public Task<Result> RemoveContactAsync(CustomerId id, ContactId contactId, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (customer, now) => customer.RemoveContact(contactId, now), cancellationToken);

    private async Task<Result> ChangeAsync(
        CustomerId id, uint? expectedVersion, Func<Customer, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        var customer = await customers.GetForUpdateAsync(id, expectedVersion, cancellationToken);
        if (customer.IsFailure)
        {
            return customer.Error!;
        }

        var changed = change(customer.Value, timeProvider.GetUtcNow());
        return changed.IsFailure ? changed : await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static Result<CustomerDetails> ToDetails(CustomerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var address = Address.Create(input.Street, input.PostalCode, input.City, input.Country);
        return address.IsFailure
            ? address.Error!
            : CustomerDetails.Create(input.Kind, input.Name, input.VatId, input.Email, input.Phone, address.Value, input.Language);
    }

    private static Result<ContactDetails> ToDetails(ContactInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return ContactDetails.Create(input.FirstName, input.LastName, input.Email, input.Phone, input.Position);
    }
}
