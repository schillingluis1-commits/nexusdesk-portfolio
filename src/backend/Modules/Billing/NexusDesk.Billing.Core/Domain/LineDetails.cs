using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Core.Domain;

/// <summary>The editable content of an invoice line, validated as a whole. Prices are net; tax rates in percent.</summary>
public sealed record LineDetails(string Description, decimal Quantity, string Unit, decimal UnitPrice, decimal TaxRate)
{
    public const int DescriptionMaxLength = 1000;
    public const decimal Max = 1_000_000_000m;

    public static Result<LineDetails> Create(string? description, decimal? quantity, string? unit, decimal? unitPrice, decimal? taxRate)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return BillingErrors.DescriptionRequired;
        }

        var text = description.Trim();
        if (text.Length > DescriptionMaxLength)
        {
            return BillingErrors.TooLong("Line.Description", "Line description", DescriptionMaxLength);
        }

        if (quantity is not { } q || q <= 0 || q > Max || Decimals.Exceed(q, 4))
        {
            return BillingErrors.QuantityInvalid;
        }

        if (unit is null || !UnitCodes.IsKnown(unit))
        {
            return BillingErrors.UnitInvalid;
        }

        // Negative prices are allowed: a "discount" line lowers the total.
        if (unitPrice is not { } price || Math.Abs(price) > Max || Decimals.Exceed(price, 4))
        {
            return BillingErrors.UnitPriceInvalid;
        }

        if (taxRate is not { } rate || rate < 0 || rate > 100 || Decimals.Exceed(rate, 2))
        {
            return BillingErrors.TaxRateInvalid;
        }

        return new LineDetails(text, q, unit, price, rate);
    }
}

internal static class Decimals
{
    public static bool Exceed(decimal value, int decimals) => decimal.Round(value, decimals) != value;
}
