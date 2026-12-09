using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>All expected failures of the CRM module. Codes are part of the API contract.</summary>
public static class CrmErrors
{
    public static readonly Error CustomerNotFound =
        Error.NotFound("Crm.Customer.NotFound", "The customer was not found.");

    public static readonly Error CustomerArchived =
        Error.Conflict("Crm.Customer.Archived", "Archived customers can't be changed. Reactivate the customer first.");

    public static readonly Error CustomerModified =
        Error.PreconditionFailed("Crm.Customer.Modified", "The customer was changed by someone else. Reload it and try again.");

    public static readonly Error KindInvalid =
        Error.Validation("Crm.Customer.Kind.Invalid", "Customer type must be 'Company' or 'Person'.");

    public static readonly Error LanguageInvalid =
        Error.Validation("Crm.Customer.Language.Invalid", "Language must be 'de' (German) or 'en' (English).");

    public static readonly Error NameRequired =
        Error.Validation("Crm.Customer.Name.Required", "Customer name is required.");

    public static readonly Error CountryInvalid =
        Error.Validation("Crm.Address.Country.Invalid", "Country must be a two-letter ISO code such as 'DE'.");

    public static readonly Error ContactNotFound =
        Error.NotFound("Crm.Contact.NotFound", "The contact was not found.");

    public static readonly Error ContactLastNameRequired =
        Error.Validation("Crm.Contact.LastName.Required", "Last name is required.");

    public static readonly Error ContactLimitReached =
        Error.Conflict("Crm.Contact.LimitReached", $"A customer can have at most {Customer.MaxContacts} contacts.");

    public static readonly Error StatusFilterInvalid =
        Error.Validation("Crm.Status.Invalid", "Status must be 'active', 'archived' or 'all'.");

    public static readonly Error CursorInvalid =
        Error.Validation("Crm.Cursor.Invalid", "The page cursor is invalid. Start again from the first page.");

    public static Error EmailInvalid(string field) =>
        Error.Validation($"Crm.{field}.Invalid", "A valid email address is required.");

    public static Error TooLong(string field, string label, int maxLength) =>
        Error.Validation($"Crm.{field}.TooLong", $"{label} must be at most {maxLength} characters.");
}
