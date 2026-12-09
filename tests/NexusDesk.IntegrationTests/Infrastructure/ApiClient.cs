using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;

namespace NexusDesk.IntegrationTests.Infrastructure;

/// <summary>
/// An HTTP client that behaves like the Angular app in a browser: keeps cookies and copies the
/// XSRF-TOKEN cookie into the X-XSRF-TOKEN header on state-changing requests.
/// </summary>
public sealed class ApiClient : IDisposable
{
    private static readonly Uri BaseAddress = new("http://localhost");

    private ApiClient(HttpClient http, CookieContainer cookies)
    {
        Http = http;
        Cookies = cookies;
    }

    public HttpClient Http { get; }

    public CookieContainer Cookies { get; }

    public static async Task<ApiClient> CreateAsync(WebApplicationFactory<Program> factory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(factory);

        var cookies = new CookieContainer();
        var http = factory.CreateDefaultClient(BaseAddress, new XsrfHeaderHandler(cookies), new CookieContainerHandler(cookies));
        var client = new ApiClient(http, cookies);

        // Like the app on startup: fetch the CSRF token cookie.
        using var response = await http.GetAsync("/api/v1/auth/antiforgery", cancellationToken);
        response.EnsureSuccessStatusCode();
        return client;
    }

    public string? Cookie(string name) => Cookies.GetCookies(BaseAddress)[name]?.Value;

    public Task<HttpResponseMessage> PostAsync(string url, object? body, CancellationToken cancellationToken) =>
        Http.PostAsJsonAsync(url, body ?? new { }, cancellationToken);

    /// <summary>Sends a JSON body with an optional If-Match header (the ETag of the version the change is based on).</summary>
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, string? ifMatch, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await Http.SendAsync(request, cancellationToken);
    }

    /// <summary>Creates a customer and returns it; fails the test on anything but 201.</summary>
    public async Task<CustomerDto> CreateCustomerAsync(string name, CancellationToken cancellationToken, string kind = "Company", string? city = null)
    {
        using var response = await PostAsync("/api/v1/customers", new { kind, name, billingAddress = new { city } }, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDto>(cancellationToken))!;
    }

    /// <summary>Creates a product (19 % tax, EUR, per piece unless given) and returns it; fails the test on anything but 201.</summary>
    public async Task<ProductDto> CreateProductAsync(
        string sku, string name, CancellationToken cancellationToken, decimal unitPrice = 10m, string unit = "H87")
    {
        using var response = await PostAsync(
            "/api/v1/products", new { sku, name, unit, unitPrice, currency = "EUR", taxRate = 19m }, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProductDto>(cancellationToken))!;
    }

    /// <summary>Fills in complete company details (required to issue invoices) and returns them.</summary>
    public async Task<CompanyDto> CompleteCompanyAsync(CancellationToken cancellationToken, string name = "Demo GmbH")
    {
        var current = (await Http.GetFromJsonAsync<CompanyDto>("/api/v1/tenant/company", cancellationToken))!;
        using var response = await SendAsync(HttpMethod.Put, "/api/v1/tenant/company", new
        {
            name,
            street = "Marktplatz 2",
            postalCode = "20095",
            city = "Hamburg",
            country = "DE",
            vatId = "DE123456789",
            iban = "DE89 3704 0044 0532 0130 00",
        }, current.ETag, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CompanyDto>(cancellationToken))!;
    }

    /// <summary>A customer with a complete billing address (required to issue invoices).</summary>
    public async Task<CustomerDto> CreateBillableCustomerAsync(string name, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("/api/v1/customers", new
        {
            kind = "Company",
            name,
            billingAddress = new { street = "Hauptstr. 1", postalCode = "10115", city = "Berlin", country = "DE" },
        }, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CustomerDto>(cancellationToken))!;
    }

    /// <summary>Starts a draft for the customer; fails the test on anything but 201.</summary>
    public async Task<InvoiceDto> CreateDraftAsync(Guid customerId, CancellationToken cancellationToken)
    {
        using var response = await PostAsync("/api/v1/invoices", new { customerId }, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<InvoiceDto>(cancellationToken))!;
    }

    /// <summary>Sends a request that must succeed and returns the invoice it answers with.</summary>
    public async Task<InvoiceDto> InvoiceAsync(HttpMethod method, string url, object? body, string? ifMatch, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, url, body, ifMatch, cancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        return (await response.Content.ReadFromJsonAsync<InvoiceDto>(cancellationToken))!;
    }

    /// <summary>A draft with one line (100 € + 19 %) and a service date, ready to issue.</summary>
    public async Task<InvoiceDto> CreateIssuableDraftAsync(Guid customerId, CancellationToken cancellationToken, decimal unitPrice = 100m)
    {
        var draft = await CreateDraftAsync(customerId, cancellationToken);
        var url = $"/api/v1/invoices/{draft.Id}";
        await InvoiceAsync(HttpMethod.Post, url + "/lines",
            new { description = "Consulting", quantity = 1m, unit = "HUR", unitPrice, taxRate = 19m }, null, cancellationToken);
        var current = await InvoiceAsync(HttpMethod.Get, url, null, null, cancellationToken);
        return await InvoiceAsync(
            HttpMethod.Put, url, new { customerId, serviceDate = "2026-12-01", paymentTermDays = 14 }, current.ETag, cancellationToken);
    }

    /// <summary>Registers a new organization with a unique email and returns the credentials used.</summary>
    public async Task<(string Email, string Password, MeDto Me)> RegisterAsync(string organizationName, CancellationToken cancellationToken)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        const string password = "correct horse battery staple";

        using var response = await PostAsync("/api/v1/auth/register", new
        {
            organizationName,
            displayName = "Test User",
            email,
            password,
        }, cancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeDto>(cancellationToken);
        return (email, password, me!);
    }

    public void Dispose() => Http.Dispose();

    private sealed class XsrfHeaderHandler(CookieContainer cookies) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head
                && cookies.GetCookies(BaseAddress)["XSRF-TOKEN"]?.Value is { } token)
            {
                request.Headers.Add("X-XSRF-TOKEN", token);
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}

// Response shapes as the client sees them (deliberately not shared with the API: tests check the wire format).
public sealed record TenantDto(Guid Id, string Name, string Slug, string DefaultCurrency);

public sealed record MeDto(Guid UserId, string Email, string DisplayName, string Role, TenantDto Tenant);

public sealed record MemberDto(Guid UserId, string DisplayName, string Email, string Role, DateTimeOffset JoinedAt);

public sealed record AddressDto(string? Street, string? PostalCode, string? City, string? Country);

public sealed record ContactDto(Guid Id, string? FirstName, string LastName, string? Email, string? Phone, string? Position, bool IsPrimary);

public sealed record CustomerDto(
    Guid Id, string Number, string Kind, string Name, string? VatId, string? Email, string? Phone, AddressDto BillingAddress,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, uint Version, List<ContactDto> Contacts, string Language = "de")
{
    public string ETag => $"\"{Version}\"";
}

public sealed record CustomerSummaryDto(
    Guid Id, string Number, string Kind, string Name, string? Email, string? Phone, string? City, string Status, string? PrimaryContact);

public sealed record CustomerPageDto(List<CustomerSummaryDto> Items, string? NextCursor);

public sealed record ProductDto(
    Guid Id, string Sku, string Name, string? Description, string Unit, decimal UnitPrice, string Currency, decimal TaxRate,
    string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, uint Version)
{
    public string ETag => $"\"{Version}\"";
}

public sealed record ProductSummaryDto(
    Guid Id, string Sku, string Name, string Unit, decimal UnitPrice, string Currency, decimal TaxRate, string Status);

public sealed record ProductPageDto(List<ProductSummaryDto> Items, string? NextCursor);

public sealed record CompanyDto(
    string Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, string DefaultCurrency, uint Version,
    bool SmallBusiness = false)
{
    public string ETag => $"\"{Version}\"";
}

public sealed record RecipientDto(
    string CustomerNumber, string Name, string? VatId, string? Street, string? PostalCode, string? City, string? Country, string? Email = null);

public sealed record IssuerDto(
    string? Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, bool SmallBusiness = false);

public sealed record InvoiceLineDto(
    Guid Id, int Position, Guid? ProductId, string Description, decimal Quantity, string Unit, decimal UnitPrice, decimal TaxRate, decimal NetAmount);

public sealed record TaxGroupDto(decimal Rate, decimal Net, decimal Tax);

public sealed record PaymentDto(Guid Id, decimal Amount, DateOnly PaidOn, string Method, string? Reference);

public sealed record InvoiceReferenceDto(Guid Id, string? Number);

public sealed record InvoiceDto(
    Guid Id, string Kind, string? Number, string Status, string Currency, Guid CustomerId, RecipientDto Recipient, IssuerDto? Issuer,
    DateOnly? IssueDate, DateOnly? ServiceDate, DateOnly? ServiceEndDate, int PaymentTermDays, DateOnly? DueDate, string? Notes,
    List<InvoiceLineDto> Lines, List<TaxGroupDto> Taxes, decimal TotalNet, decimal TotalTax, decimal TotalGross, decimal AmountPaid,
    decimal AmountDue, List<PaymentDto> Payments, InvoiceReferenceDto? CancelsInvoice, InvoiceReferenceDto? CancelledBy,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, uint Version, string VatTreatment = "Standard", string Language = "de",
    string? BuyerReference = null)
{
    public string ETag => $"\"{Version}\"";
}

public sealed record InvoiceSummaryDto(
    Guid Id, string Kind, string? Number, string Status, string CustomerName, string CustomerNumber, DateOnly? IssueDate,
    DateOnly? DueDate, decimal TotalGross, decimal AmountDue, string Currency);

public sealed record InvoicePageDto(List<InvoiceSummaryDto> Items, string? NextCursor);

public sealed record ProblemDto(int Status, string? Title, string? Detail, string? Code);

public sealed record AuditChangeDto(string Field, string? Old, string? New);

public sealed record AuditEntryDto(
    long Id, DateTimeOffset OccurredAt, string? UserName, string EntityType, Guid EntityId, string? EntityLabel, string? Part,
    string Action, List<AuditChangeDto> Changes);

public sealed record AuditLogDto(List<AuditEntryDto> Items, string? NextCursor);
