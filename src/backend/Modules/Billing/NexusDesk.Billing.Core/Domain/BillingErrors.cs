using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Core.Domain;

/// <summary>All expected failures of the Billing module. Codes are part of the API contract.</summary>
public static class BillingErrors
{
    public static readonly Error InvoiceNotFound =
        Error.NotFound("Billing.Invoice.NotFound", "The invoice was not found.");

    public static readonly Error InvoiceModified =
        Error.PreconditionFailed("Billing.Invoice.Modified", "The invoice was changed by someone else. Reload it and try again.");

    public static readonly Error NotDraft =
        Error.Conflict("Billing.Invoice.NotDraft", "Only draft invoices can be changed. Issued invoices are final; cancel them instead.");

    public static readonly Error CustomerNotFound =
        Error.Validation("Billing.Invoice.Customer.NotFound", "The customer was not found.");

    public static readonly Error CustomerArchived =
        Error.Conflict("Billing.Invoice.Customer.Archived", "Archived customers can't be invoiced. Reactivate the customer first.");

    public static readonly Error ProductNotFound =
        Error.Validation("Billing.Line.Product.NotFound", "The product was not found.");

    public static readonly Error ProductArchived =
        Error.Conflict("Billing.Line.Product.Archived", "Archived products can't be invoiced. Reactivate the product first.");

    public static readonly Error ProductCurrencyMismatch =
        Error.Conflict("Billing.Line.Product.Currency", "The product's price is in a different currency than the invoice.");

    public static readonly Error LineNotFound =
        Error.NotFound("Billing.Line.NotFound", "The invoice line was not found.");

    public static readonly Error LineLimitReached =
        Error.Conflict("Billing.Line.LimitReached", $"An invoice can have at most {Invoice.MaxLines} lines.");

    public static readonly Error DescriptionRequired =
        Error.Validation("Billing.Line.Description.Required", "Line description is required.");

    public static readonly Error QuantityInvalid =
        Error.Validation("Billing.Line.Quantity.Invalid", "Quantity must be greater than 0 with at most 4 decimal places.");

    public static readonly Error UnitInvalid =
        Error.Validation("Billing.Line.Unit.Invalid", "Unit must be a known unit code such as 'H87' (piece) or 'HUR' (hour).");

    public static readonly Error UnitPriceInvalid =
        Error.Validation("Billing.Line.UnitPrice.Invalid", "Unit price must be at most 1,000,000,000 (also negative, for discounts) with at most 4 decimal places.");

    public static readonly Error TaxRateInvalid =
        Error.Validation("Billing.Line.TaxRate.Invalid", "Tax rate must be a percentage between 0 and 100 with at most 2 decimal places.");

    public static readonly Error ServicePeriodInvalid =
        Error.Validation("Billing.Invoice.ServicePeriod.Invalid", "The end of the service period can't be before its start.");

    public static readonly Error PaymentTermInvalid =
        Error.Validation("Billing.Invoice.PaymentTerm.Invalid", "Payment term must be between 0 and 365 days.");

    public static readonly Error ServiceDateRequired =
        Error.Validation("Billing.Invoice.ServiceDate.Required", "Enter the date of service or delivery before issuing (required on German invoices).");

    public static readonly Error NoLines =
        Error.Validation("Billing.Invoice.NoLines", "Add at least one line before issuing.");

    public static readonly Error TotalNotPositive =
        Error.Validation("Billing.Invoice.Total.NotPositive", "The invoice total must be greater than 0. Use a cancellation to reverse an invoice.");

    public static readonly Error RecipientIncomplete =
        Error.Validation("Billing.Invoice.Recipient.Incomplete", "The customer's billing address is incomplete (street, postal code, city and country are required on invoices).");

    public static readonly Error CompanyIncomplete =
        Error.Validation("Billing.Invoice.Company.Incomplete", "Your company details are incomplete: address and VAT ID or tax number are required on invoices. Complete them under Settings.");

    public static readonly Error NotPayable =
        Error.Conflict("Billing.Invoice.NotPayable", "Payments can only be recorded for issued, not fully paid invoices.");

    public static readonly Error PaymentAmountInvalid =
        Error.Validation("Billing.Payment.Amount.Invalid", "Payment amount must be greater than 0 with at most 2 decimal places.");

    public static readonly Error PaymentExceedsAmountDue =
        Error.Validation("Billing.Payment.Amount.TooHigh", "The payment is higher than the amount still due.");

    public static readonly Error PaymentDateInvalid =
        Error.Validation("Billing.Payment.Date.Invalid", "The payment date is required and can't be in the future.");

    public static readonly Error PaymentMethodInvalid =
        Error.Validation("Billing.Payment.Method.Invalid", "Payment method must be 'BankTransfer', 'Cash', 'Card' or 'Other'.");

    public static readonly Error NotCancellable =
        Error.Conflict("Billing.Invoice.NotCancellable", "Only issued invoices without payments can be cancelled.");

    public static readonly Error VatTreatmentInvalid =
        Error.Validation(
            "Billing.Invoice.VatTreatment.Invalid",
            "VAT treatment must be 'Standard', 'SmallBusiness', 'ReverseCharge', 'IntraCommunitySupply' or 'Export'.");

    public static readonly Error LanguageInvalid =
        Error.Validation("Billing.Invoice.Language.Invalid", "Language must be 'de' (German) or 'en' (English).");

    public static readonly Error SmallBusinessRequired =
        Error.Validation(
            "Billing.Invoice.VatTreatment.SmallBusinessRequired",
            "Your company uses the small-business rule (§ 19 UStG), so its invoices can't charge VAT. Set the VAT treatment to 'Small business'.");

    public static readonly Error SmallBusinessNotAllowed =
        Error.Validation(
            "Billing.Invoice.VatTreatment.SmallBusinessNotAllowed",
            "Only companies that use the small-business rule (§ 19 UStG) can issue invoices without VAT on that basis. Change it under Settings or choose another VAT treatment.");

    public static readonly Error SellerVatIdRequired =
        Error.Validation(
            "Billing.Invoice.VatTreatment.SellerVatIdRequired",
            "Invoices to other countries without German VAT must show your VAT ID. Add it under Settings.");

    public static readonly Error BuyerVatIdRequired =
        Error.Validation(
            "Billing.Invoice.VatTreatment.BuyerVatIdRequired",
            "Reverse charge and intra-EU supplies need the customer's VAT ID. Add it to the customer.");

    public static readonly Error EuBusinessRequired =
        Error.Validation(
            "Billing.Invoice.VatTreatment.EuCustomerRequired",
            "Reverse charge and intra-EU supplies are only possible for customers in another EU country.");

    public static readonly Error NonEuCustomerRequired =
        Error.Validation(
            "Billing.Invoice.VatTreatment.NonEuCustomerRequired",
            "Export without VAT is only possible for customers outside the EU.");

    public static readonly Error DraftHasNoEInvoice =
        Error.Conflict("Billing.Invoice.EInvoice.Draft", "Drafts have no e-invoice yet. Issue the invoice first.");

    /// <summary>XRechnung needs more than § 14 UStG (contact and electronic addresses); <paramref name="missing"/> lists what's absent.</summary>
    public static Error XRechnungIncomplete(IEnumerable<string> missing) =>
        Error.Conflict(
            "Billing.Invoice.XRechnung.Incomplete",
            $"This invoice can't be sent as XRechnung because it lacks: {string.Join(", ", missing)}. " +
            "The PDF (ZUGFeRD) works without them. Complete the details before issuing future invoices.");

    public static readonly Error StatusFilterInvalid =
        Error.Validation("Billing.Status.Invalid", "Status must be 'all', 'draft', 'open', 'paid' or 'cancelled'.");

    public static readonly Error CursorInvalid =
        Error.Validation("Billing.Cursor.Invalid", "The page cursor is invalid. Start again from the first page.");

    public static Error TooLong(string field, string label, int maxLength) =>
        Error.Validation($"Billing.{field}.TooLong", $"{label} must be at most {maxLength} characters.");
}
