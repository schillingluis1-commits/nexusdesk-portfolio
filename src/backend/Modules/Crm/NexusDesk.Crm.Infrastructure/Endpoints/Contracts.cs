namespace NexusDesk.Crm.Infrastructure.Endpoints;

// HTTP request/response DTOs of the CRM module. Domain types never cross the API boundary.

public sealed record AddressDto(string? Street, string? PostalCode, string? City, string? Country);

/// <param name="Language">Invoice language, "de" (default) or "en".</param>
public sealed record CustomerRequest(
    string? Kind, string? Name, string? VatId, string? Email, string? Phone, AddressDto? BillingAddress, string? Language = null);

public sealed record ContactRequest(string? FirstName, string? LastName, string? Email, string? Phone, string? Position, bool IsPrimary);

public sealed record CustomerSummaryResponse(
    Guid Id, string Number, string Kind, string Name, string? Email, string? Phone, string? City, string Status, string? PrimaryContact);

/// <summary>One page of customers. Pass <c>NextCursor</c> as <c>cursor</c> to get the next page; null means last page.</summary>
public sealed record CustomerListResponse(IReadOnlyList<CustomerSummaryResponse> Items, string? NextCursor);

public sealed record ContactResponse(
    Guid Id, string? FirstName, string LastName, string? Email, string? Phone, string? Position, bool IsPrimary);

/// <summary>A customer with its contacts. <c>Version</c> equals the ETag header; send it back in If-Match when changing it.</summary>
public sealed record CustomerDetailResponse(
    Guid Id,
    string Number,
    string Kind,
    string Name,
    string? VatId,
    string? Email,
    string? Phone,
    AddressDto BillingAddress,
    string Language,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version,
    IReadOnlyList<ContactResponse> Contacts);
