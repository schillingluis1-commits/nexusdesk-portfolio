namespace NexusDesk.Crm.Contracts;

/// <summary>A customer as an invoice recipient. <c>Kind</c> is "Company" or "Person"; <c>Language</c> "de" or "en".</summary>
public sealed record CustomerInfo(
    Guid Id,
    string Number,
    string Kind,
    string Name,
    string? VatId,
    string? Email,
    string? Street,
    string? PostalCode,
    string? City,
    string? Country,
    string Language,
    bool IsActive);

/// <summary>Read access to the customers of the current organization.</summary>
public interface ICustomerDirectory
{
    /// <summary>The customer, or null if it doesn't exist in the current organization.</summary>
    Task<CustomerInfo?> FindAsync(Guid customerId, CancellationToken cancellationToken);
}
