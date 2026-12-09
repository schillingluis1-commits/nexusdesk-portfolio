using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.SharedKernel.UnitTests;

public class MoneyTests
{
    [Fact]
    public void Of_NormalizesCurrencyToUpperCase()
    {
        var money = Money.Of(10m, "eur");

        Assert.Equal("EUR", money.Currency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("E1R")]
    public void Of_RejectsInvalidCurrencyCodes(string currency)
    {
        Assert.Throws<ArgumentException>(() => Money.Of(1m, currency));
    }

    [Fact]
    public void Add_SameCurrency_SumsAmounts()
    {
        var sum = Money.Of(10.50m, "EUR") + Money.Of(0.25m, "EUR");

        Assert.Equal(Money.Of(10.75m, "EUR"), sum);
    }

    [Fact]
    public void Add_DifferentCurrencies_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Money.Of(1m, "EUR") + Money.Of(1m, "USD"));
    }

    [Fact]
    public void Subtract_SameCurrency_SubtractsAmounts()
    {
        var difference = Money.Of(10m, "EUR") - Money.Of(2.5m, "EUR");

        Assert.Equal(7.5m, difference.Amount);
    }

    [Theory]
    [InlineData(2.345, 2.35)]   // banker's rounding (to even) would give 2.34
    [InlineData(2.335, 2.34)]
    [InlineData(-2.345, -2.35)]
    [InlineData(2.344, 2.34)]
    public void Round_UsesCommercialRounding(decimal amount, decimal expected)
    {
        Assert.Equal(expected, Money.Of(amount, "EUR").Round().Amount);
    }

    [Fact]
    public void Multiply_KeepsFullPrecisionUntilRounded()
    {
        var net = Money.Of(19.99m, "EUR") * 3m;
        var tax = (net * 0.19m).Round();

        Assert.Equal(59.97m, net.Amount);
        Assert.Equal(11.39m, tax.Amount);
    }

    [Fact]
    public void Equality_IsByValue()
    {
        Assert.Equal(Money.Of(5m, "EUR"), Money.Of(5.00m, "eur"));
        Assert.NotEqual(Money.Of(5m, "EUR"), Money.Of(5m, "USD"));
    }
}
