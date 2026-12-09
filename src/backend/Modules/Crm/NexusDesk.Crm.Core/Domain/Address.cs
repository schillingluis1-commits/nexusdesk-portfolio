using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>A postal address. All parts are optional while editing; Billing checks completeness when issuing invoices.</summary>
public sealed record Address(string? Street, string? PostalCode, string? City, string? Country)
{
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;

    public static readonly Address Empty = new(null, null, null, null);

    public static Result<Address> Create(string? street, string? postalCode, string? city, string? country)
    {
        var streetValue = Text.Optional(street, StreetMaxLength, "Address.Street", "Street");
        if (streetValue.IsFailure)
        {
            return streetValue.Error!;
        }

        var postalCodeValue = Text.Optional(postalCode, PostalCodeMaxLength, "Address.PostalCode", "Postal code");
        if (postalCodeValue.IsFailure)
        {
            return postalCodeValue.Error!;
        }

        var cityValue = Text.Optional(city, CityMaxLength, "Address.City", "City");
        if (cityValue.IsFailure)
        {
            return cityValue.Error!;
        }

        // ISO 3166-1 alpha-2, stored upper-case ("de" → "DE").
        string? countryCode = null;
        if (!string.IsNullOrWhiteSpace(country))
        {
            countryCode = country.Trim().ToUpperInvariant();
            if (countryCode.Length != 2 || !countryCode.All(char.IsAsciiLetterUpper))
            {
                return CrmErrors.CountryInvalid;
            }
        }

        return new Address(streetValue.Value, postalCodeValue.Value, cityValue.Value, countryCode);
    }
}
