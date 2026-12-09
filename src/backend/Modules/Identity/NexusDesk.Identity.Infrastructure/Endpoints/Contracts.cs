namespace NexusDesk.Identity.Infrastructure.Endpoints;

// HTTP request/response DTOs of the Identity module. Domain types never cross the API boundary.

public sealed record RegisterRequest(string? OrganizationName, string? DisplayName, string? Email, string? Password);

public sealed record LoginRequest(string? Email, string? Password);

public sealed record TenantResponse(Guid Id, string Name, string Slug, string DefaultCurrency);

public sealed record MeResponse(Guid UserId, string Email, string DisplayName, string Role, TenantResponse Tenant);

public sealed record MemberResponse(Guid UserId, string DisplayName, string Email, string Role, DateTimeOffset JoinedAt);

/// <summary>The organization's name and the company details printed on invoices.</summary>
/// <param name="SmallBusiness">Kleinunternehmer (§ 19 UStG): invoices are issued without VAT.</param>
public sealed record CompanyRequest(
    string? Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, bool? SmallBusiness = null);

/// <summary>Company details. <c>Version</c> equals the ETag header; send it back in If-Match when changing them.</summary>
public sealed record CompanyResponse(
    string Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, bool SmallBusiness, string DefaultCurrency,
    uint Version);
