using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Domain;

/// <summary>All expected failures of the Identity module. Codes are part of the API contract.</summary>
public static class IdentityErrors
{
    public static readonly Error OrganizationNameRequired =
        Error.Validation("Identity.OrganizationName.Required", "Organization name is required.");

    public static readonly Error OrganizationNameTooLong =
        Error.Validation("Identity.OrganizationName.TooLong", $"Organization name must be at most {Domain.Tenant.NameMaxLength} characters.");

    public static readonly Error DisplayNameRequired =
        Error.Validation("Identity.DisplayName.Required", "Your name is required.");

    public static readonly Error DisplayNameTooLong =
        Error.Validation("Identity.DisplayName.TooLong", "Your name must be at most 100 characters.");

    public static readonly Error EmailInvalid =
        Error.Validation("Identity.Email.Invalid", "A valid email address is required.");

    public static readonly Error EmailTaken =
        Error.Conflict("Identity.Email.Taken", "An account with this email address already exists.");

    // Same message for unknown email and wrong password: don't reveal which accounts exist.
    public static readonly Error InvalidCredentials =
        Error.Unauthorized("Identity.Credentials.Invalid", "Email or password is incorrect.");

    public static readonly Error LockedOut =
        Error.Unauthorized("Identity.Account.LockedOut", "Too many failed attempts. Try again in a few minutes.");

    public static readonly Error NoMembership =
        Error.Forbidden("Identity.Membership.None", "This account does not belong to any organization.");

    public static readonly Error AlreadyMember =
        Error.Conflict("Identity.Membership.Exists", "The user is already a member of this organization.");

    public static readonly Error NotAMember =
        Error.NotFound("Identity.Membership.NotFound", "The user is not a member of this organization.");

    public static readonly Error LastOwner =
        Error.Conflict("Identity.Membership.LastOwner", "An organization must keep at least one owner.");

    public static readonly Error TenantModified =
        Error.PreconditionFailed("Identity.Tenant.Modified", "The company details were changed by someone else. Reload them and try again.");

    public static readonly Error CompanyCountryInvalid =
        Error.Validation("Identity.Company.Country.Invalid", "Country must be a two-letter ISO code such as 'DE'.");

    public static readonly Error CompanyVatIdInvalid =
        Error.Validation("Identity.Company.VatId.Invalid", "VAT ID may contain only letters and digits, e.g. DE123456789.");

    public static readonly Error CompanyEmailInvalid =
        Error.Validation("Identity.Company.Email.Invalid", "A valid email address is required.");

    public static readonly Error CompanyIbanInvalid =
        Error.Validation("Identity.Company.Iban.Invalid", "This IBAN is not valid. Check it for typos.");

    public static readonly Error CompanyBicInvalid =
        Error.Validation("Identity.Company.Bic.Invalid", "A BIC has 8 or 11 letters and digits.");

    public static Error CompanyFieldTooLong(string field, string label, int maxLength) =>
        Error.Validation($"Identity.Company.{field}.TooLong", $"{label} must be at most {maxLength} characters.");

    public static Error PasswordRejected(string reason) =>
        Error.Validation("Identity.Password.Rejected", reason);
}
