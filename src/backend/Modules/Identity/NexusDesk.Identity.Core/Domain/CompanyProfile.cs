using System.Globalization;
using System.Numerics;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Domain;

/// <summary>
/// The organization's details that German invoices must show (§ 14 UStG): postal address and VAT ID or tax number,
/// plus contact and bank details for the invoice footer. Everything is optional while editing; Billing checks
/// completeness when an invoice is issued.
/// </summary>
/// <param name="SmallBusiness">
/// The company uses the small-business rule (Kleinunternehmer, § 19 UStG): its invoices show no VAT and must say why.
/// </param>
public sealed record CompanyProfile(
    string? Street,
    string? PostalCode,
    string? City,
    string? Country,
    string? VatId,
    string? TaxNumber,
    string? Email,
    string? Phone,
    string? Iban,
    string? Bic,
    string? BankName,
    bool SmallBusiness)
{
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int VatIdMaxLength = 20;
    public const int TaxNumberMaxLength = 30;
    public const int EmailMaxLength = 256;
    public const int PhoneMaxLength = 50;
    public const int IbanMaxLength = 34;
    public const int BankNameMaxLength = 100;

    public static readonly CompanyProfile Empty = new(null, null, null, null, null, null, null, null, null, null, null, false);

    public static Result<CompanyProfile> Create(
        string? street, string? postalCode, string? city, string? country, string? vatId, string? taxNumber,
        string? email, string? phone, string? iban, string? bic, string? bankName, bool smallBusiness = false)
    {
        street = Trim(street);
        postalCode = Trim(postalCode);
        city = Trim(city);
        country = Trim(country)?.ToUpperInvariant();
        vatId = Compact(vatId);
        taxNumber = Trim(taxNumber);
        email = Trim(email);
        phone = Trim(phone);
        iban = Compact(iban);
        bic = Compact(bic);
        bankName = Trim(bankName);

        (string? Value, int Max, string Field, string Label)[] texts =
        [
            (street, StreetMaxLength, "Street", "Street"),
            (postalCode, PostalCodeMaxLength, "PostalCode", "Postal code"),
            (city, CityMaxLength, "City", "City"),
            (taxNumber, TaxNumberMaxLength, "TaxNumber", "Tax number"),
            (phone, PhoneMaxLength, "Phone", "Phone"),
            (bankName, BankNameMaxLength, "BankName", "Bank name"),
        ];
        foreach (var (value, max, field, label) in texts)
        {
            if (value?.Length > max)
            {
                return IdentityErrors.CompanyFieldTooLong(field, label, max);
            }
        }

        if (country is not null && (country.Length != 2 || !country.All(char.IsAsciiLetterUpper)))
        {
            return IdentityErrors.CompanyCountryInvalid;
        }

        if (vatId is not null && (vatId.Length > VatIdMaxLength || !vatId.All(char.IsAsciiLetterOrDigit)))
        {
            return IdentityErrors.CompanyVatIdInvalid;
        }

        if (email is not null && !EmailAddress.IsValid(email, EmailMaxLength))
        {
            return IdentityErrors.CompanyEmailInvalid;
        }

        if (iban is not null && !IsValidIban(iban))
        {
            return IdentityErrors.CompanyIbanInvalid;
        }

        if (bic is not null && (bic.Length is not (8 or 11) || !bic.All(char.IsAsciiLetterOrDigit)))
        {
            return IdentityErrors.CompanyBicInvalid;
        }

        return new CompanyProfile(street, postalCode, city, country, vatId, taxNumber, email, phone, iban, bic, bankName, smallBusiness);
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Upper case without spaces: "de 89 3704…" → "DE893704…", the form printed on invoices.</summary>
    private static string? Compact(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : string.Concat(value.Where(ch => !char.IsWhiteSpace(ch))).ToUpperInvariant();

    /// <summary>ISO 13616: country code, two check digits, then the account; the check digits make "mod 97 = 1".</summary>
    internal static bool IsValidIban(string iban)
    {
        if (iban.Length is < 15 or > IbanMaxLength
            || !char.IsAsciiLetterUpper(iban[0]) || !char.IsAsciiLetterUpper(iban[1])
            || !char.IsAsciiDigit(iban[2]) || !char.IsAsciiDigit(iban[3])
            || !iban.All(char.IsAsciiLetterOrDigit))
        {
            return false;
        }

        // Move the first four characters to the end and replace letters by numbers (A = 10 … Z = 35).
        var rearranged = iban[4..] + iban[..4];
        var digits = string.Concat(rearranged.Select(ch => char.IsAsciiDigit(ch)
            ? ch.ToString()
            : (ch - 'A' + 10).ToString(CultureInfo.InvariantCulture)));
        return BigInteger.Parse(digits, CultureInfo.InvariantCulture) % 97 == 1;
    }
}
