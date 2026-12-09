using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Catalog.Core.Domain;

/// <summary>All expected failures of the Catalog module. Codes are part of the API contract.</summary>
public static class CatalogErrors
{
    public static readonly Error ProductNotFound =
        Error.NotFound("Catalog.Product.NotFound", "The product was not found.");

    public static readonly Error ProductArchived =
        Error.Conflict("Catalog.Product.Archived", "Archived products can't be changed. Reactivate the product first.");

    public static readonly Error ProductModified =
        Error.PreconditionFailed("Catalog.Product.Modified", "The product was changed by someone else. Reload it and try again.");

    public static readonly Error SkuRequired =
        Error.Validation("Catalog.Product.Sku.Required", "SKU is required.");

    public static readonly Error SkuInvalid =
        Error.Validation(
            "Catalog.Product.Sku.Invalid",
            $"SKU may contain only letters, digits and - _ . / and must be at most {ProductDetails.SkuMaxLength} characters.");

    public static readonly Error SkuTaken =
        Error.Conflict("Catalog.Product.Sku.Taken", "Another product already has this SKU.");

    public static readonly Error NameRequired =
        Error.Validation("Catalog.Product.Name.Required", "Product name is required.");

    public static readonly Error UnitInvalid =
        Error.Validation("Catalog.Product.Unit.Invalid", "Unit must be one of: " + string.Join(", ", UnitCodes.All) + ".");

    public static readonly Error UnitPriceRequired =
        Error.Validation("Catalog.Product.UnitPrice.Required", "Unit price is required.");

    public static readonly Error UnitPriceInvalid =
        Error.Validation(
            "Catalog.Product.UnitPrice.Invalid",
            "Unit price must be between 0 and 1,000,000,000 with at most 4 decimal places.");

    public static readonly Error CurrencyInvalid =
        Error.Validation("Catalog.Product.Currency.Invalid", "Currency must be a three-letter ISO 4217 code such as 'EUR'.");

    public static readonly Error TaxRateRequired =
        Error.Validation("Catalog.Product.TaxRate.Required", "Tax rate is required.");

    public static readonly Error TaxRateInvalid =
        Error.Validation("Catalog.Product.TaxRate.Invalid", "Tax rate must be a percentage between 0 and 100 with at most 2 decimal places.");

    public static readonly Error StatusFilterInvalid =
        Error.Validation("Catalog.Status.Invalid", "Status must be 'active', 'archived' or 'all'.");

    public static readonly Error CursorInvalid =
        Error.Validation("Catalog.Cursor.Invalid", "The page cursor is invalid. Start again from the first page.");

    public static Error TooLong(string field, string label, int maxLength) =>
        Error.Validation($"Catalog.{field}.TooLong", $"{label} must be at most {maxLength} characters.");
}
