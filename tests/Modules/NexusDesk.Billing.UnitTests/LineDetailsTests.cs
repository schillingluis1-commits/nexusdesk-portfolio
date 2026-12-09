using System.Globalization;
using NexusDesk.Billing.Core.Domain;

namespace NexusDesk.Billing.UnitTests;

public class LineDetailsTests
{
    private static decimal D(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);

    [Fact]
    public void ValidLine_IsTrimmed() =>
        Assert.Equal("Consulting", LineDetails.Create("  Consulting ", 1m, "HUR", 100m, 19m).Value.Description);

    [Theory]
    [InlineData(null, "1", "HUR", "1", "19", "Billing.Line.Description.Required")]
    [InlineData("x", "0", "HUR", "1", "19", "Billing.Line.Quantity.Invalid")]
    [InlineData("x", "-1", "HUR", "1", "19", "Billing.Line.Quantity.Invalid")]
    [InlineData("x", "0.00001", "HUR", "1", "19", "Billing.Line.Quantity.Invalid")]
    [InlineData("x", "1", "hour", "1", "19", "Billing.Line.Unit.Invalid")]
    [InlineData("x", "1", "HUR", "1.00001", "19", "Billing.Line.UnitPrice.Invalid")]
    [InlineData("x", "1", "HUR", "1000000000.01", "19", "Billing.Line.UnitPrice.Invalid")]
    [InlineData("x", "1", "HUR", "1", "100.5", "Billing.Line.TaxRate.Invalid")]
    [InlineData("x", "1", "HUR", "1", "-1", "Billing.Line.TaxRate.Invalid")]
    public void InvalidLines_AreRejected(string? description, string quantity, string unit, string price, string rate, string code) =>
        Assert.Equal(code, LineDetails.Create(description, D(quantity), unit, D(price), D(rate)).Error!.Code);

    [Fact]
    public void NegativePrices_AreAllowed_ForDiscounts() =>
        Assert.True(LineDetails.Create("Discount", 1m, "LS", -50m, 19m).IsSuccess);

    [Fact]
    public void MissingNumbers_AreRejected()
    {
        Assert.Equal(BillingErrors.QuantityInvalid, LineDetails.Create("x", null, "HUR", 1m, 19m).Error);
        Assert.Equal(BillingErrors.UnitPriceInvalid, LineDetails.Create("x", 1m, "HUR", null, 19m).Error);
        Assert.Equal(BillingErrors.TaxRateInvalid, LineDetails.Create("x", 1m, "HUR", 1m, null).Error);
    }
}
