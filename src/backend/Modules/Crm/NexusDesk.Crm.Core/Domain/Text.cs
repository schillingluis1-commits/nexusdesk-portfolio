using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>Input normalization shared by the CRM value objects: trim, empty → null, length limits.</summary>
internal static class Text
{
    public static Result<string?> Optional(string? value, int maxLength, string field, string label)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return trimmed is not null && trimmed.Length > maxLength
            ? CrmErrors.TooLong(field, label, maxLength)
            : trimmed;
    }

    public static Result<string?> OptionalEmail(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return (string?)null;
        }

        return EmailAddress.IsValid(value, Customer.EmailMaxLength) ? value.Trim() : CrmErrors.EmailInvalid(field);
    }
}
