using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Core.Domain;

/// <summary>
/// The editable data of a product, validated and normalized as a whole.
/// <see cref="UnitPrice"/> is the net price (without tax) of one <see cref="Unit"/>;
/// <see cref="TaxRate"/> is a percentage (19 means 19 %).
/// </summary>
public sealed record ProductDetails(string Sku, string Name, string? Description, string Unit, Money UnitPrice, decimal TaxRate)
{
    public const int SkuMaxLength = 40;
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    /// <summary>Matches the database column numeric(19,4).</summary>
    public const int UnitPriceDecimals = 4;
    public const decimal UnitPriceMax = 1_000_000_000m;

    /// <summary>Matches the database column numeric(5,2).</summary>
    public const int TaxRateDecimals = 2;

    public static Result<ProductDetails> Create(
        string? sku, string? name, string? description, string? unit, decimal? unitPrice, string? currency, decimal? taxRate)
    {
        var skuValue = NormalizeSku(sku);
        if (skuValue.IsFailure)
        {
            return skuValue.Error!;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return CatalogErrors.NameRequired;
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            return CatalogErrors.TooLong("Product.Name", "Product name", NameMaxLength);
        }

        var trimmedDescription = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (trimmedDescription?.Length > DescriptionMaxLength)
        {
            return CatalogErrors.TooLong("Product.Description", "Description", DescriptionMaxLength);
        }

        // Exact codes only: "h87" or " H87" are not silently accepted as something they might not mean.
        if (unit is null || !UnitCodes.IsKnown(unit))
        {
            return CatalogErrors.UnitInvalid;
        }

        if (unitPrice is not { } price)
        {
            return CatalogErrors.UnitPriceRequired;
        }

        if (price < 0 || price > UnitPriceMax || HasMoreDecimals(price, UnitPriceDecimals))
        {
            return CatalogErrors.UnitPriceInvalid;
        }

        var currencyCode = currency?.Trim().ToUpperInvariant();
        if (currencyCode is null || currencyCode.Length != 3 || !currencyCode.All(char.IsAsciiLetterUpper))
        {
            return CatalogErrors.CurrencyInvalid;
        }

        if (taxRate is not { } rate)
        {
            return CatalogErrors.TaxRateRequired;
        }

        if (rate < 0 || rate > 100 || HasMoreDecimals(rate, TaxRateDecimals))
        {
            return CatalogErrors.TaxRateInvalid;
        }

        return new ProductDetails(skuValue.Value, trimmedName, trimmedDescription, unit, Money.Of(price, currencyCode), rate);
    }

    /// <summary>
    /// Trimmed and upper-cased, so "abc-1" and "ABC-1" are the same SKU (they would be indistinguishable on paper).
    /// Letters, digits and - _ . / only: SKUs end up in file names, URLs and barcodes.
    /// </summary>
    private static Result<string> NormalizeSku(string? sku)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            return CatalogErrors.SkuRequired;
        }

        var normalized = sku.Trim().ToUpperInvariant();
        return normalized.Length <= SkuMaxLength && normalized.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '/')
            ? normalized
            : CatalogErrors.SkuInvalid;
    }

    private static bool HasMoreDecimals(decimal value, int decimals) => decimal.Round(value, decimals) != value;
}
