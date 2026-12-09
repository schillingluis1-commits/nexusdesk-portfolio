using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>The editable master data of a customer, validated and normalized as a whole.</summary>
/// <param name="Language">Language of documents sent to the customer (invoices): an ISO 639-1 code from <see cref="Languages"/>.</param>
public sealed record CustomerDetails(
    CustomerKind Kind, string Name, string? VatId, string? Email, string? Phone, Address BillingAddress, string Language)
{
    /// <summary>Languages NexusDesk can write invoices in; German first (default).</summary>
    public static readonly IReadOnlyList<string> Languages = ["de", "en"];

    public const int NameMaxLength = 200;
    public const int VatIdMaxLength = 20;
    public const int PhoneMaxLength = 50;

    public static Result<CustomerDetails> Create(
        string? kind, string? name, string? vatId, string? email, string? phone, Address billingAddress, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(billingAddress);

        // Explicit mapping: Enum.TryParse would also accept "1" or "company".
        CustomerKind? parsedKind = kind switch
        {
            nameof(CustomerKind.Company) => CustomerKind.Company,
            nameof(CustomerKind.Person) => CustomerKind.Person,
            _ => null,
        };
        if (parsedKind is null)
        {
            return CrmErrors.KindInvalid;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return CrmErrors.NameRequired;
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            return CrmErrors.TooLong("Customer.Name", "Customer name", NameMaxLength);
        }

        var vatIdValue = Text.Optional(vatId, VatIdMaxLength, "Customer.VatId", "VAT ID");
        if (vatIdValue.IsFailure)
        {
            return vatIdValue.Error!;
        }

        var emailValue = Text.OptionalEmail(email, "Customer.Email");
        if (emailValue.IsFailure)
        {
            return emailValue.Error!;
        }

        var phoneValue = Text.Optional(phone, PhoneMaxLength, "Customer.Phone", "Phone");
        if (phoneValue.IsFailure)
        {
            return phoneValue.Error!;
        }

        var languageValue = string.IsNullOrWhiteSpace(language) ? Languages[0] : language.Trim().ToLowerInvariant();
        if (!Languages.Contains(languageValue))
        {
            return CrmErrors.LanguageInvalid;
        }

        return new CustomerDetails(
            parsedKind.Value, trimmedName, vatIdValue.Value, emailValue.Value, phoneValue.Value, billingAddress, languageValue);
    }
}
