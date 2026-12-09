using NexusDesk.Billing.Core.Domain;
using NexusDesk.Catalog.Contracts;
using NexusDesk.Crm.Contracts;
using NexusDesk.Identity.Contracts;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Core.Application;

/// <summary>Draft header. <c>VatTreatment</c> and <c>Language</c> keep their current value when null.</summary>
public sealed record DraftInput(
    Guid? CustomerId,
    DateOnly? ServiceDate,
    DateOnly? ServiceEndDate,
    int? PaymentTermDays,
    string? Notes,
    string? VatTreatment = null,
    string? Language = null,
    string? BuyerReference = null);

/// <summary>A line from a product (<c>ProductId</c> set; empty fields are taken from the product) or a free line (all fields required).</summary>
public sealed record LineInput(Guid? ProductId, string? Description, decimal? Quantity, string? Unit, decimal? UnitPrice, decimal? TaxRate);

public sealed record PaymentInput(decimal? Amount, DateOnly? PaidOn, string? Method, string? Reference);

/// <summary>
/// Write use cases of the Invoice aggregate (pattern: see CustomerCommands). Customers, products and the company
/// are read through the other modules' Contracts; the invoice keeps its own copy of what it shows.
/// </summary>
public sealed class InvoiceCommands(
    IInvoiceRepository invoices,
    IInvoiceNumbers numbers,
    IBillingUnitOfWork unitOfWork,
    ICustomerDirectory customers,
    IProductCatalog products,
    ICompanyDirectory company,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    /// <summary>Starts a draft for a customer, in the organization's currency.</summary>
    public async Task<Result<InvoiceId>> CreateDraftAsync(Guid? customerId, CancellationToken cancellationToken)
    {
        var customer = await FindInvoiceableCustomerAsync(customerId, cancellationToken);
        if (customer.IsFailure)
        {
            return customer.Error!;
        }

        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");
        var seller = await company.GetCurrentAsync(cancellationToken);
        var invoice = Invoice.CreateDraft(
            tenantId, seller.DefaultCurrency, customer.Value.Id, Parties.ToRecipient(customer.Value), customer.Value.Language, seller.SmallBusiness,
            timeProvider.GetUtcNow());

        invoices.Add(invoice);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? invoice.Id : saved.Error!;
    }

    public async Task<Result> UpdateDraftAsync(InvoiceId id, uint expectedVersion, DraftInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        VatTreatment? treatment = null;
        if (input.VatTreatment is not null)
        {
            treatment = ParseVatTreatment(input.VatTreatment);
            if (treatment is null)
            {
                return BillingErrors.VatTreatmentInvalid;
            }
        }

        var customer = await FindInvoiceableCustomerAsync(input.CustomerId, cancellationToken);
        if (customer.IsFailure)
        {
            return customer.Error!;
        }

        return await ChangeAsync(id, expectedVersion, (invoice, now) => invoice.UpdateDraft(
            customer.Value.Id, Parties.ToRecipient(customer.Value), input.ServiceDate, input.ServiceEndDate,
            input.PaymentTermDays ?? Invoice.DefaultPaymentTermDays, input.Notes,
            treatment ?? invoice.VatTreatment, input.Language ?? invoice.Language, input.BuyerReference, now), cancellationToken);
    }

    /// <summary>Deletes a draft. Issued invoices can't be deleted (GoBD); they are cancelled instead.</summary>
    public async Task<Result> DeleteDraftAsync(InvoiceId id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var invoice = await invoices.GetForUpdateAsync(id, expectedVersion, cancellationToken);
        if (invoice.IsFailure)
        {
            return invoice.Error!;
        }

        if (invoice.Value.Status != InvoiceStatus.Draft)
        {
            return BillingErrors.NotDraft;
        }

        invoices.Remove(invoice.Value);
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result<InvoiceLineId>> AddLineAsync(InvoiceId id, uint? expectedVersion, LineInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var invoice = await invoices.GetForUpdateAsync(id, expectedVersion, cancellationToken);
        if (invoice.IsFailure)
        {
            return invoice.Error!;
        }

        var details = await ToDetailsAsync(input, invoice.Value.Currency, cancellationToken);
        if (details.IsFailure)
        {
            return details.Error!;
        }

        var added = invoice.Value.AddLine(input.ProductId, details.Value, timeProvider.GetUtcNow());
        if (added.IsFailure)
        {
            return added.Error!;
        }

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? added.Value : saved.Error!;
    }

    public Task<Result> UpdateLineAsync(
        InvoiceId id, InvoiceLineId lineId, uint? expectedVersion, LineInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Editing a line never re-reads the product: the line is the invoice's own copy.
        var details = LineDetails.Create(input.Description, input.Quantity, input.Unit, input.UnitPrice, input.TaxRate);
        return details.IsFailure
            ? Task.FromResult<Result>(details.Error!)
            : ChangeAsync(id, expectedVersion, (invoice, now) => invoice.UpdateLine(lineId, details.Value, now), cancellationToken);
    }

    public Task<Result> RemoveLineAsync(InvoiceId id, InvoiceLineId lineId, uint? expectedVersion, CancellationToken cancellationToken) =>
        ChangeAsync(id, expectedVersion, (invoice, now) => invoice.RemoveLine(lineId, now), cancellationToken);

    /// <summary>
    /// Issues a draft with the next gap-free number. Recipient and issuer are read fresh and frozen on the invoice.
    /// Number reservation and save happen in one transaction: if anything fails, the number is given back.
    /// </summary>
    public async Task<Result> IssueAsync(InvoiceId id, uint expectedVersion, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var invoice = await invoices.GetForUpdateAsync(id, expectedVersion, ct);
            if (invoice.IsFailure)
            {
                return invoice.Error!;
            }

            var customer = await customers.FindAsync(invoice.Value.CustomerId, ct);
            if (customer is null)
            {
                return BillingErrors.CustomerNotFound;
            }

            if (!customer.IsActive)
            {
                return BillingErrors.CustomerArchived;
            }

            var issuer = Parties.ToIssuer(await company.GetCurrentAsync(ct));
            var recipient = Parties.ToRecipient(customer);
            var check = invoice.Value.CanIssue(issuer, recipient);
            if (check.IsFailure)
            {
                return check;
            }

            var today = BillingCalendar.Today(timeProvider);
            var number = await numbers.NextAsync(tenantId, today.Year, ct);
            var issued = invoice.Value.Issue(number, issuer, recipient, today, timeProvider.GetUtcNow());
            return issued.IsFailure ? issued : await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);
    }

    public Task<Result> RecordPaymentAsync(InvoiceId id, uint? expectedVersion, PaymentInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.Amount is not { } amount)
        {
            return Task.FromResult<Result>(BillingErrors.PaymentAmountInvalid);
        }

        if (input.PaidOn is not { } paidOn)
        {
            return Task.FromResult<Result>(BillingErrors.PaymentDateInvalid);
        }

        // Explicit mapping: Enum.TryParse would also accept "1" or "cash".
        PaymentMethod? method = input.Method switch
        {
            nameof(PaymentMethod.BankTransfer) => PaymentMethod.BankTransfer,
            nameof(PaymentMethod.Cash) => PaymentMethod.Cash,
            nameof(PaymentMethod.Card) => PaymentMethod.Card,
            nameof(PaymentMethod.Other) => PaymentMethod.Other,
            _ => null,
        };
        if (method is null)
        {
            return Task.FromResult<Result>(BillingErrors.PaymentMethodInvalid);
        }

        return ChangeAsync(id, expectedVersion, (invoice, now) =>
            invoice.RecordPayment(amount, paidOn, method.Value, input.Reference, BillingCalendar.Today(timeProvider), now), cancellationToken);
    }

    /// <summary>Cancels an issued invoice by issuing a cancellation invoice (own number from the same sequence).</summary>
    public async Task<Result<InvoiceId>> CancelAsync(InvoiceId id, uint? expectedVersion, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var invoice = await invoices.GetForUpdateAsync(id, expectedVersion, ct);
            if (invoice.IsFailure)
            {
                return Result<InvoiceId>.Failure(invoice.Error!);
            }

            // Checked before reserving a number (Cancel checks again).
            if (invoice.Value is not { Kind: InvoiceKind.Invoice, Status: InvoiceStatus.Issued, Payments.Count: 0 })
            {
                return Result<InvoiceId>.Failure(BillingErrors.NotCancellable);
            }

            var today = BillingCalendar.Today(timeProvider);
            var number = await numbers.NextAsync(tenantId, today.Year, ct);
            var cancellation = invoice.Value.Cancel(number, today, timeProvider.GetUtcNow());
            if (cancellation.IsFailure)
            {
                return Result<InvoiceId>.Failure(cancellation.Error!);
            }

            invoices.Add(cancellation.Value);
            var saved = await unitOfWork.SaveChangesAsync(ct);
            return saved.IsSuccess ? Result<InvoiceId>.Success(cancellation.Value.Id) : Result<InvoiceId>.Failure(saved.Error!);
        }, cancellationToken);
    }

    private async Task<Result> ChangeAsync(
        InvoiceId id, uint? expectedVersion, Func<Invoice, DateTimeOffset, Result> change, CancellationToken cancellationToken)
    {
        var invoice = await invoices.GetForUpdateAsync(id, expectedVersion, cancellationToken);
        if (invoice.IsFailure)
        {
            return invoice.Error!;
        }

        var changed = change(invoice.Value, timeProvider.GetUtcNow());
        return changed.IsFailure ? changed : await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<Result<CustomerInfo>> FindInvoiceableCustomerAsync(Guid? customerId, CancellationToken cancellationToken)
    {
        var customer = customerId is { } value ? await customers.FindAsync(value, cancellationToken) : null;
        if (customer is null)
        {
            return BillingErrors.CustomerNotFound;
        }

        return customer.IsActive ? customer : BillingErrors.CustomerArchived;
    }

    /// <summary>A product line takes everything the request leaves empty from the product, at today's price.</summary>
    private async Task<Result<LineDetails>> ToDetailsAsync(LineInput input, string currency, CancellationToken cancellationToken)
    {
        if (input.ProductId is not { } productId)
        {
            return LineDetails.Create(input.Description, input.Quantity, input.Unit, input.UnitPrice, input.TaxRate);
        }

        var product = await products.FindAsync(productId, cancellationToken);
        if (product is null)
        {
            return BillingErrors.ProductNotFound;
        }

        if (!product.IsActive)
        {
            return BillingErrors.ProductArchived;
        }

        if (input.UnitPrice is null && product.Currency != currency)
        {
            return BillingErrors.ProductCurrencyMismatch;
        }

        return LineDetails.Create(
            input.Description ?? (product.Description is null ? product.Name : $"{product.Name}\n{product.Description}"),
            input.Quantity,
            input.Unit ?? product.Unit,
            input.UnitPrice ?? product.UnitPrice,
            input.TaxRate ?? product.TaxRate);
    }

    // Explicit mapping: Enum.TryParse would also accept "1" or "export".
    private static VatTreatment? ParseVatTreatment(string value) => value switch
    {
        nameof(VatTreatment.Standard) => VatTreatment.Standard,
        nameof(VatTreatment.SmallBusiness) => VatTreatment.SmallBusiness,
        nameof(VatTreatment.ReverseCharge) => VatTreatment.ReverseCharge,
        nameof(VatTreatment.IntraCommunitySupply) => VatTreatment.IntraCommunitySupply,
        nameof(VatTreatment.Export) => VatTreatment.Export,
        _ => null,
    };

}
