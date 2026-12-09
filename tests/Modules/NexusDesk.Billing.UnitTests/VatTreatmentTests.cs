using NexusDesk.Billing.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Billing.UnitTests;

public class VatTreatmentTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddMinutes(5);

    private static readonly Recipient FrenchBusiness =
        new("C-00002", "Société Exemple SARL", "FR12345678901", "1 Rue de la Paix", "75002", "Paris", "FR", "compta@exemple.fr");

    private static readonly Recipient SwissCustomer = new("C-00003", "Beispiel AG", null, "Bahnhofstr. 1", "8001", "Zürich", "CH");

    private static Invoice DraftWith(VatTreatment treatment, Recipient recipient, string language = "de")
    {
        var invoice = TestData.Draft();
        invoice.AddLine(null, TestData.Line(price: 100m, taxRate: 19m), TestData.Now);
        invoice.AddLine(null, TestData.Line(price: 50m, taxRate: 7m), TestData.Now);
        Assert.True(invoice.UpdateDraft(invoice.CustomerId, recipient, TestData.Today, null, 14, null, treatment, language, "PO-4711", Later).IsSuccess);
        return invoice;
    }

    [Fact]
    public void Standard_ChargesEachLinesRate()
    {
        var invoice = DraftWith(VatTreatment.Standard, TestData.Recipient);

        Assert.Equal(150m, invoice.TotalNet);
        Assert.Equal(19m + 3.50m, invoice.TotalTax);
        Assert.Equal("PO-4711", invoice.BuyerReference);
    }

    [Theory]
    [InlineData(VatTreatment.SmallBusiness, "E")]
    [InlineData(VatTreatment.ReverseCharge, "AE")]
    [InlineData(VatTreatment.IntraCommunitySupply, "K")]
    [InlineData(VatTreatment.Export, "G")]
    public void OtherTreatments_ChargeNoVat_InOneCategory(VatTreatment treatment, string category)
    {
        var invoice = DraftWith(treatment, FrenchBusiness);

        Assert.Equal(0m, invoice.TotalTax);
        Assert.Equal(150m, invoice.TotalGross);
        var group = Assert.Single(InvoiceTotals.TaxGroups(treatment, invoice.Lines.Select(l => (l.NetAmount, l.TaxRate))));
        Assert.Equal(new TaxGroup(category, 0m, 150m, 0m), group);
    }

    [Fact]
    public void SwitchingBackToStandard_RestoresTheLinesRates()
    {
        var invoice = DraftWith(VatTreatment.ReverseCharge, FrenchBusiness);

        invoice.UpdateDraft(invoice.CustomerId, FrenchBusiness, TestData.Today, null, 14, null, VatTreatment.Standard, "de", null, Later);

        Assert.Equal(22.50m, invoice.TotalTax);
    }

    [Fact]
    public void SmallBusiness_IsRequiredExactlyForSmallBusinesses()
    {
        var smallBusiness = TestData.Issuer with { SmallBusiness = true };

        Assert.Equal(BillingErrors.SmallBusinessRequired, DraftWith(VatTreatment.Standard, TestData.Recipient).CanIssue(smallBusiness, TestData.Recipient).Error);
        Assert.Equal(BillingErrors.SmallBusinessNotAllowed, DraftWith(VatTreatment.SmallBusiness, TestData.Recipient).CanIssue(TestData.Issuer, TestData.Recipient).Error);
        Assert.True(DraftWith(VatTreatment.SmallBusiness, TestData.Recipient).CanIssue(smallBusiness, TestData.Recipient).IsSuccess);
    }

    [Fact]
    public void SmallBusinessCompanies_StartDraftsWithoutVat()
    {
        var invoice = Invoice.CreateDraft(TenantId.New(), "EUR", Guid.NewGuid(), TestData.Recipient, "en", smallBusiness: true, TestData.Now);

        Assert.Equal(VatTreatment.SmallBusiness, invoice.VatTreatment);
        Assert.Equal("en", invoice.Language);
    }

    [Theory]
    [InlineData(VatTreatment.ReverseCharge)]
    [InlineData(VatTreatment.IntraCommunitySupply)]
    public void EuTreatments_NeedBothVatIds_AndABusinessInAnotherEuCountry(VatTreatment treatment)
    {
        Assert.True(DraftWith(treatment, FrenchBusiness).CanIssue(TestData.Issuer, FrenchBusiness).IsSuccess);

        Assert.Equal(BillingErrors.SellerVatIdRequired,
            DraftWith(treatment, FrenchBusiness).CanIssue(TestData.Issuer with { VatId = null, TaxNumber = "12/345/67890" }, FrenchBusiness).Error);
        var noVatId = FrenchBusiness with { VatId = null };
        Assert.Equal(BillingErrors.BuyerVatIdRequired, DraftWith(treatment, noVatId).CanIssue(TestData.Issuer, noVatId).Error);
        var german = TestData.Recipient with { VatId = "DE987654321" };
        Assert.Equal(BillingErrors.EuBusinessRequired, DraftWith(treatment, german).CanIssue(TestData.Issuer, german).Error);
        var swiss = SwissCustomer with { VatId = "CHE-123.456.789" };
        Assert.Equal(BillingErrors.EuBusinessRequired, DraftWith(treatment, swiss).CanIssue(TestData.Issuer, swiss).Error);
    }

    [Fact]
    public void Export_IsOnlyForCustomersOutsideTheEu()
    {
        Assert.True(DraftWith(VatTreatment.Export, SwissCustomer).CanIssue(TestData.Issuer, SwissCustomer).IsSuccess);
        Assert.Equal(BillingErrors.NonEuCustomerRequired, DraftWith(VatTreatment.Export, FrenchBusiness).CanIssue(TestData.Issuer, FrenchBusiness).Error);
    }

    [Fact]
    public void Language_AndReference_AreValidated()
    {
        var invoice = TestData.Draft();

        Assert.Equal(BillingErrors.LanguageInvalid,
            invoice.UpdateDraft(invoice.CustomerId, TestData.Recipient, null, null, 14, null, VatTreatment.Standard, "fr", null, Later).Error);
        Assert.Equal("Billing.Invoice.BuyerReference.TooLong",
            invoice.UpdateDraft(invoice.CustomerId, TestData.Recipient, null, null, 14, null, VatTreatment.Standard, "de", new string('x', 101), Later).Error!.Code);
    }

    [Fact]
    public void Cancellation_KeepsTheTreatment_AndReversesWithoutVat()
    {
        var invoice = DraftWith(VatTreatment.ReverseCharge, FrenchBusiness, "en");
        invoice.Issue("RE-2026-00001", TestData.Issuer, FrenchBusiness, TestData.Today, Later);

        var cancellation = invoice.Cancel("RE-2026-00002", TestData.Today, Later).Value;

        Assert.Equal(VatTreatment.ReverseCharge, cancellation.VatTreatment);
        Assert.Equal("en", cancellation.Language);
        Assert.Equal(-150m, cancellation.TotalGross);
        Assert.Equal(0m, cancellation.TotalTax);
    }
}
