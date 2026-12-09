using NexusDesk.Crm.Core.Domain;

namespace NexusDesk.Crm.UnitTests;

public class DetailsTests
{
    [Fact]
    public void CustomerDetails_TrimsAndTurnsBlankIntoNull()
    {
        var details = CustomerDetails.Create("Person", "  Ada Lovelace ", "   ", " ada@example.com ", "", Address.Empty).Value;

        Assert.Equal(CustomerKind.Person, details.Kind);
        Assert.Equal("Ada Lovelace", details.Name);
        Assert.Null(details.VatId);
        Assert.Equal("ada@example.com", details.Email);
        Assert.Null(details.Phone);
    }

    [Fact]
    public void CustomerDetails_InvoiceLanguage_DefaultsToGerman_AndAcceptsEnglish()
    {
        Assert.Equal("de", CustomerDetails.Create("Company", "Acme", null, null, null, Address.Empty).Value.Language);
        Assert.Equal("en", CustomerDetails.Create("Company", "Acme", null, null, null, Address.Empty, " EN ").Value.Language);
        Assert.Equal(CrmErrors.LanguageInvalid, CustomerDetails.Create("Company", "Acme", null, null, null, Address.Empty, "fr").Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("company")]
    [InlineData("0")]
    [InlineData("Supplier")]
    public void CustomerDetails_RejectsUnknownKinds(string? kind)
    {
        Assert.Equal(CrmErrors.KindInvalid, CustomerDetails.Create(kind, "Acme", null, null, null, Address.Empty).Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void CustomerDetails_RequiresAName(string? name)
    {
        Assert.Equal(CrmErrors.NameRequired, CustomerDetails.Create("Company", name, null, null, null, Address.Empty).Error);
    }

    [Fact]
    public void CustomerDetails_RejectsTooLongNames()
    {
        var result = CustomerDetails.Create("Company", new string('x', CustomerDetails.NameMaxLength + 1), null, null, null, Address.Empty);

        Assert.Equal("Crm.Customer.Name.TooLong", result.Error!.Code);
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("Ada <ada@example.com>")]
    [InlineData("ada@localhost")]
    public void CustomerDetails_RejectsInvalidEmails(string email)
    {
        var result = CustomerDetails.Create("Company", "Acme", null, email, null, Address.Empty);

        Assert.Equal("Crm.Customer.Email.Invalid", result.Error!.Code);
    }

    [Fact]
    public void Address_NormalizesCountryToUpperCase()
    {
        var address = Address.Create(" Hauptstr. 1 ", "10115", "Berlin", " de ").Value;

        Assert.Equal(new Address("Hauptstr. 1", "10115", "Berlin", "DE"), address);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("DEU")]
    [InlineData("1A")]
    [InlineData("Ü1")]
    public void Address_RejectsInvalidCountries(string country)
    {
        Assert.Equal(CrmErrors.CountryInvalid, Address.Create(null, null, null, country).Error);
    }

    [Fact]
    public void Address_AllowsEverythingEmpty()
    {
        Assert.Equal(Address.Empty, Address.Create(null, " ", "", null).Value);
    }

    [Fact]
    public void ContactDetails_RequiresOnlyALastName()
    {
        var contact = ContactDetails.Create(null, " Doe ", null, null, null).Value;

        Assert.Null(contact.FirstName);
        Assert.Equal("Doe", contact.LastName);
        Assert.Equal(CrmErrors.ContactLastNameRequired, ContactDetails.Create("Jane", " ", null, null, null).Error);
    }
}
