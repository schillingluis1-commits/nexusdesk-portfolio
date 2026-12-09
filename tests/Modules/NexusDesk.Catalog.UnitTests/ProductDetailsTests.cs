using NexusDesk.Catalog.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.UnitTests;

public class ProductDetailsTests
{
    private static Result<ProductDetails> Create(
        string? sku = "SKU-1", string? name = "Widget", string? description = null, string? unit = "H87",
        decimal? price = 9.99m, string? currency = "EUR", decimal? taxRate = 19m) =>
        ProductDetails.Create(sku, name, description, unit, price, currency, taxRate);

    [Fact]
    public void ValidInput_IsNormalized()
    {
        var details = Create(sku: "  ab-12/x.y_z ", name: "  Widget ", description: "   ", price: 0.0125m, currency: "eur", taxRate: 7.5m).Value;

        Assert.Equal("AB-12/X.Y_Z", details.Sku);
        Assert.Equal("Widget", details.Name);
        Assert.Null(details.Description);
        Assert.Equal(Money.Of(0.0125m, "EUR"), details.UnitPrice);
        Assert.Equal(7.5m, details.TaxRate);
    }

    [Theory]
    [InlineData(null, "Catalog.Product.Sku.Required")]
    [InlineData("  ", "Catalog.Product.Sku.Required")]
    [InlineData("has space", "Catalog.Product.Sku.Invalid")]
    [InlineData("ÄRGER", "Catalog.Product.Sku.Invalid")]
    [InlineData("A%B", "Catalog.Product.Sku.Invalid")]
    [InlineData("12345678901234567890123456789012345678901", "Catalog.Product.Sku.Invalid")] // 41 characters
    public void InvalidSku_IsRejected(string? sku, string code) =>
        Assert.Equal(code, Create(sku: sku).Error!.Code);

    [Fact]
    public void SkuOfMaximumLength_IsAccepted() =>
        Assert.True(Create(sku: new string('A', ProductDetails.SkuMaxLength)).IsSuccess);

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Name_IsRequired(string? name) =>
        Assert.Equal(CatalogErrors.NameRequired, Create(name: name).Error);

    [Fact]
    public void TooLongTexts_AreRejected()
    {
        Assert.Equal("Catalog.Product.Name.TooLong", Create(name: new string('x', 201)).Error!.Code);
        Assert.Equal("Catalog.Product.Description.TooLong", Create(description: new string('x', 2001)).Error!.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("h87")] // codes are exact
    [InlineData("PCS")]
    public void UnknownUnit_IsRejected(string? unit) =>
        Assert.Equal(CatalogErrors.UnitInvalid, Create(unit: unit).Error);

    [Fact]
    public void EveryKnownUnit_IsAccepted() =>
        Assert.All(UnitCodes.All, unit => Assert.True(Create(unit: unit).IsSuccess, unit));

    [Fact]
    public void Price_IsRequired() =>
        Assert.Equal(CatalogErrors.UnitPriceRequired, Create(price: null).Error);

    [Theory]
    [InlineData("-0.01")]
    [InlineData("0.00001")] // more than 4 decimal places
    [InlineData("1000000000.01")]
    public void InvalidPrice_IsRejected(string price) =>
        Assert.Equal(CatalogErrors.UnitPriceInvalid, Create(price: decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)).Error);

    [Theory]
    [InlineData("0")]
    [InlineData("1000000000")]
    [InlineData("12.3400")] // trailing zeros are not extra precision
    public void BoundaryPrices_AreAccepted(string price) =>
        Assert.True(Create(price: decimal.Parse(price, System.Globalization.CultureInfo.InvariantCulture)).IsSuccess);

    [Theory]
    [InlineData(null)]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    public void InvalidCurrency_IsRejected(string? currency) =>
        Assert.Equal(CatalogErrors.CurrencyInvalid, Create(currency: currency).Error);

    [Fact]
    public void TaxRate_IsRequired() =>
        Assert.Equal(CatalogErrors.TaxRateRequired, Create(taxRate: null).Error);

    [Theory]
    [InlineData("-1")]
    [InlineData("100.01")]
    [InlineData("7.125")]
    public void InvalidTaxRate_IsRejected(string rate) =>
        Assert.Equal(CatalogErrors.TaxRateInvalid, Create(taxRate: decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)).Error);

    [Theory]
    [InlineData("0")]
    [InlineData("100")]
    public void BoundaryTaxRates_AreAccepted(string rate) =>
        Assert.True(Create(taxRate: decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)).IsSuccess);
}
