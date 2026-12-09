using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Identity.UnitTests;

public class CompanyProfileTests
{
    private static SharedKernel.Results.Result<CompanyProfile> Create(
        string? country = "DE", string? vatId = null, string? email = null, string? iban = null, string? bic = null, string? street = null) =>
        CompanyProfile.Create(street, null, null, country, vatId, null, email, null, iban, bic, null);

    [Fact]
    public void Input_IsNormalized_AsPrintedOnInvoices()
    {
        var profile = CompanyProfile.Create(
            " Marktplatz 2 ", "20095", "Hamburg", "de", "de 123 456 789", " 22/815/08151 ", "billing@demo.example", null,
            "de89 3704 0044 0532 0130 00", "cobadeffxxx", "   ").Value;

        Assert.Equal("Marktplatz 2", profile.Street);
        Assert.Equal("DE", profile.Country);
        Assert.Equal("DE123456789", profile.VatId);
        Assert.Equal("22/815/08151", profile.TaxNumber);
        Assert.Equal("DE89370400440532013000", profile.Iban);
        Assert.Equal("COBADEFFXXX", profile.Bic);
        Assert.Null(profile.BankName);
    }

    [Theory]
    [InlineData("DE89370400440532013000")] // Germany
    [InlineData("GB82WEST12345698765432")] // United Kingdom
    [InlineData("AT611904300234573201")]   // Austria
    public void ValidIbans_AreAccepted(string iban) => Assert.True(CompanyProfile.IsValidIban(iban));

    [Theory]
    [InlineData("DE89370400440532013001")] // one digit off: check digits catch typos
    [InlineData("DE8937040044")]           // too short
    [InlineData("8937040044053201300000")] // no country code
    public void InvalidIbans_AreRejected(string iban) =>
        Assert.Equal(IdentityErrors.CompanyIbanInvalid, Create(iban: iban).Error);

    [Theory]
    [InlineData("D", "Identity.Company.Country.Invalid")]
    [InlineData("DE1", "Identity.Company.Country.Invalid")]
    public void InvalidCountries_AreRejected(string country, string code) =>
        Assert.Equal(code, Create(country: country).Error!.Code);

    [Fact]
    public void OtherFields_AreValidated()
    {
        Assert.Equal(IdentityErrors.CompanyVatIdInvalid, Create(vatId: "DE-123").Error);
        Assert.Equal(IdentityErrors.CompanyEmailInvalid, Create(email: "nope").Error);
        Assert.Equal(IdentityErrors.CompanyBicInvalid, Create(bic: "COBADE").Error);
        Assert.Equal("Identity.Company.Street.TooLong", Create(street: new string('x', 201)).Error!.Code);
    }

    [Fact]
    public void EverythingIsOptional() => Assert.Equal(CompanyProfile.Empty, Create(country: null).Value);

    [Fact]
    public async Task UpdateCompany_RenamesAndReplacesTheProfile()
    {
        var tenant = Tenant.Create("Old Name", "old-name", UserId.New(), DateTimeOffset.UnixEpoch).Value;
        var tenants = new FakeTenants { Stored = tenant };
        var handler = new UpdateCompanyHandler(tenants, new FakeUnitOfWork(), new FixedUser(tenant.Id));

        var result = await handler.HandleAsync(
            new UpdateCompanyCommand(" New Name ", "Marktplatz 2", "20095", "Hamburg", "DE", "DE123456789", null, null, null, null, null, null),
            7, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal("New Name", tenant.Name);
        Assert.Equal("Hamburg", tenant.Company.City);
        Assert.Equal(7u, tenants.LastExpectedVersion);
    }

    [Fact]
    public async Task UpdateCompany_WithInvalidInput_DoesNotLoad()
    {
        var tenants = new FakeTenants();
        var handler = new UpdateCompanyHandler(tenants, new FakeUnitOfWork(), new FixedUser(TenantId.New()));

        var result = await handler.HandleAsync(
            new UpdateCompanyCommand("Name", null, null, null, "Germany", null, null, null, null, null, null, null),
            1, TestContext.Current.CancellationToken);

        Assert.Equal(IdentityErrors.CompanyCountryInvalid, result.Error);
        Assert.Null(tenants.LastExpectedVersion);
    }

    private sealed class FixedUser(TenantId tenantId) : ICurrentUser
    {
        public UserId? UserId => null;

        public string? UserName => null;


        public TenantId? TenantId => tenantId;
    }
}
