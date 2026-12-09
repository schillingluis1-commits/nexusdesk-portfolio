using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Crm.Core.Domain;

/// <summary>The editable data of a contact person, validated and normalized as a whole.</summary>
public sealed record ContactDetails(string? FirstName, string LastName, string? Email, string? Phone, string? Position)
{
    public const int NameMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int PositionMaxLength = 100;

    public static Result<ContactDetails> Create(string? firstName, string? lastName, string? email, string? phone, string? position)
    {
        if (string.IsNullOrWhiteSpace(lastName))
        {
            return CrmErrors.ContactLastNameRequired;
        }

        var lastNameValue = Text.Optional(lastName, NameMaxLength, "Contact.LastName", "Last name");
        if (lastNameValue.IsFailure)
        {
            return lastNameValue.Error!;
        }

        var firstNameValue = Text.Optional(firstName, NameMaxLength, "Contact.FirstName", "First name");
        if (firstNameValue.IsFailure)
        {
            return firstNameValue.Error!;
        }

        var emailValue = Text.OptionalEmail(email, "Contact.Email");
        if (emailValue.IsFailure)
        {
            return emailValue.Error!;
        }

        var phoneValue = Text.Optional(phone, PhoneMaxLength, "Contact.Phone", "Phone");
        if (phoneValue.IsFailure)
        {
            return phoneValue.Error!;
        }

        var positionValue = Text.Optional(position, PositionMaxLength, "Contact.Position", "Position");
        if (positionValue.IsFailure)
        {
            return positionValue.Error!;
        }

        return new ContactDetails(firstNameValue.Value, lastNameValue.Value!, emailValue.Value, phoneValue.Value, positionValue.Value);
    }
}
