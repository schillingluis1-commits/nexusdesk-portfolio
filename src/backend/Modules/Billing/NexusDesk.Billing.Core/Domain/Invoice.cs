using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.Core.Domain;

/// <summary>
/// An invoice (or a cancellation invoice) of a tenant. Aggregate root for its lines and payments.
/// <list type="bullet">
/// <item>Drafts can be edited freely and deleted; they have no number.</item>
/// <item><see cref="Issue"/> assigns the gap-free number and freezes recipient, issuer and amounts (GoBD: an issued
/// invoice is never changed or deleted).</item>
/// <item>An issued invoice is reversed by <see cref="Cancel"/>, which creates a cancellation invoice with negated lines.</item>
/// <item>Payments move an issued invoice to PartiallyPaid and Paid; they can't exceed the amount due.</item>
/// </list>
/// Every change sets <see cref="UpdatedAt"/>, so the root row is always written and the optimistic concurrency
/// check covers the whole aggregate (see Customer).
/// </summary>
public sealed class Invoice : AggregateRoot<InvoiceId>
{
    public const int MaxLines = 200;
    public const int NotesMaxLength = 2000;
    public const int ReferenceMaxLength = 100;
    public const int DefaultPaymentTermDays = 14;

    /// <summary>Languages invoices can be written in (ISO 639-1); the customer's choice is the default.</summary>
    public static readonly IReadOnlyList<string> Languages = ["de", "en"];

    private readonly List<InvoiceLine> _lines = [];
    private readonly List<Payment> _payments = [];

    // Used by the factory methods and by EF Core materialization.
    private Invoice(InvoiceId id, TenantId tenantId, InvoiceKind kind, string currency, DateTimeOffset createdAt)
        : base(id)
    {
        TenantId = tenantId;
        Kind = kind;
        Currency = currency;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public TenantId TenantId { get; private set; }

    public InvoiceKind Kind { get; private set; }

    /// <summary>E.g. "RE-2026-00042". Null while the invoice is a draft.</summary>
    public string? Number { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>ISO 4217 code; all lines are in this currency.</summary>
    public string Currency { get; private set; }

    /// <summary>The CRM customer. No foreign key: modules own their data (see <see cref="Recipient"/>).</summary>
    public Guid CustomerId { get; private set; }

    public Recipient Recipient { get; private set; } = null!;

    /// <summary><see cref="Issuer.None"/> until the invoice is issued.</summary>
    public Issuer Issuer { get; private set; } = Issuer.None;

    public DateOnly? IssueDate { get; private set; }

    /// <summary>Date of delivery or service ("Leistungsdatum"); start of the period when <see cref="ServiceEndDate"/> is set.</summary>
    public DateOnly? ServiceDate { get; private set; }

    public DateOnly? ServiceEndDate { get; private set; }

    public int PaymentTermDays { get; private set; }

    /// <summary>Issue date + payment term; set when issued.</summary>
    public DateOnly? DueDate { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>Whether and why VAT is charged; the same for all lines.</summary>
    public VatTreatment VatTreatment { get; private set; }

    /// <summary>Language of the invoice document: "de" or "en".</summary>
    public string Language { get; private set; } = "de";

    /// <summary>The customer's reference, e.g. an order number or, for public authorities, the Leitweg-ID (XRechnung BT-10).</summary>
    public string? BuyerReference { get; private set; }

    /// <summary>On a cancellation invoice: the invoice it reverses.</summary>
    public InvoiceId? CancelsInvoiceId { get; private set; }

    /// <summary>On a cancelled invoice: the cancellation invoice that reversed it.</summary>
    public InvoiceId? CancelledByInvoiceId { get; private set; }

    public decimal TotalNet { get; private set; }

    public decimal TotalTax { get; private set; }

    public decimal TotalGross { get; private set; }

    public decimal AmountPaid { get; private set; }

    public decimal AmountDue => Kind == InvoiceKind.Invoice && Status is InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid
        ? TotalGross - AmountPaid
        : 0m;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<InvoiceLine> Lines => _lines.AsReadOnly();

    public IReadOnlyList<Payment> Payments => _payments.AsReadOnly();

    /// <summary>
    /// Starts a draft. <paramref name="smallBusiness"/>: the company uses § 19 UStG, so the draft starts without VAT;
    /// <paramref name="language"/> is the customer's (falls back to German).
    /// </summary>
    public static Invoice CreateDraft(
        TenantId tenantId, string currency, Guid customerId, Recipient recipient, string? language, bool smallBusiness, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        ArgumentNullException.ThrowIfNull(recipient);

        return new Invoice(InvoiceId.New(), tenantId, InvoiceKind.Invoice, currency, now)
        {
            Status = InvoiceStatus.Draft,
            CustomerId = customerId,
            Recipient = recipient,
            PaymentTermDays = DefaultPaymentTermDays,
            VatTreatment = smallBusiness ? VatTreatment.SmallBusiness : VatTreatment.Standard,
            Language = language is not null && Languages.Contains(language) ? language : Languages[0],
        };
    }

    /// <summary>Replaces the draft's header data.</summary>
    public Result UpdateDraft(
        Guid customerId, Recipient recipient, DateOnly? serviceDate, DateOnly? serviceEndDate, int paymentTermDays, string? notes,
        VatTreatment vatTreatment, string language, string? buyerReference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(recipient);

        if (!Languages.Contains(language))
        {
            return BillingErrors.LanguageInvalid;
        }

        var trimmedReference = string.IsNullOrWhiteSpace(buyerReference) ? null : buyerReference.Trim();
        if (trimmedReference?.Length > ReferenceMaxLength)
        {
            return BillingErrors.TooLong("Invoice.BuyerReference", "Reference", ReferenceMaxLength);
        }

        if (serviceEndDate is not null && (serviceDate is null || serviceEndDate < serviceDate))
        {
            return BillingErrors.ServicePeriodInvalid;
        }

        if (paymentTermDays is < 0 or > 365)
        {
            return BillingErrors.PaymentTermInvalid;
        }

        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (trimmedNotes?.Length > NotesMaxLength)
        {
            return BillingErrors.TooLong("Invoice.Notes", "Notes", NotesMaxLength);
        }

        return EditDraft(now, () =>
        {
            CustomerId = customerId;
            Recipient = recipient;
            ServiceDate = serviceDate;
            ServiceEndDate = serviceEndDate;
            PaymentTermDays = paymentTermDays;
            Notes = trimmedNotes;
            VatTreatment = vatTreatment;
            Language = language;
            BuyerReference = trimmedReference;
            return Result.Success();
        });
    }

    public Result<InvoiceLineId> AddLine(Guid? productId, LineDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);

        var id = InvoiceLineId.New();
        var result = EditDraft(now, () =>
        {
            if (_lines.Count >= MaxLines)
            {
                return BillingErrors.LineLimitReached;
            }

            _lines.Add(new InvoiceLine(id, TenantId, Id, _lines.Count + 1, productId, details));
            return Result.Success();
        });

        return result.IsSuccess ? id : result.Error!;
    }

    public Result UpdateLine(InvoiceLineId lineId, LineDetails details, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        return EditDraft(now, () =>
        {
            var line = _lines.Find(l => l.Id == lineId);
            if (line is null)
            {
                return BillingErrors.LineNotFound;
            }

            line.Apply(details);
            return Result.Success();
        });
    }

    public Result RemoveLine(InvoiceLineId lineId, DateTimeOffset now) =>
        EditDraft(now, () =>
        {
            var line = _lines.Find(l => l.Id == lineId);
            if (line is null)
            {
                return BillingErrors.LineNotFound;
            }

            _lines.Remove(line);
            var position = 1;
            foreach (var remaining in _lines.OrderBy(l => l.Position))
            {
                remaining.Position = position++;
            }

            return Result.Success();
        });

    /// <summary>
    /// Whether the draft can be issued to <paramref name="recipient"/> by <paramref name="issuer"/>: § 14 UStG content
    /// and the conditions of the VAT treatment. Checked before a number is reserved, so invalid drafts don't hold the
    /// number sequence lock.
    /// </summary>
    public Result CanIssue(Issuer issuer, Recipient recipient)
    {
        ArgumentNullException.ThrowIfNull(issuer);
        ArgumentNullException.ThrowIfNull(recipient);

        if (Status != InvoiceStatus.Draft)
        {
            return BillingErrors.NotDraft;
        }

        if (_lines.Count == 0)
        {
            return BillingErrors.NoLines;
        }

        if (TotalGross <= 0)
        {
            return BillingErrors.TotalNotPositive;
        }

        if (ServiceDate is null)
        {
            return BillingErrors.ServiceDateRequired;
        }

        if (!recipient.IsComplete)
        {
            return BillingErrors.RecipientIncomplete;
        }

        if (!issuer.IsComplete)
        {
            return BillingErrors.CompanyIncomplete;
        }

        return CheckVatTreatment(issuer, recipient);
    }

    /// <summary>
    /// Makes the draft a final invoice: assigns <paramref name="number"/>, freezes the current recipient and issuer
    /// data, and fixes issue and due date. Irreversible.
    /// </summary>
    public Result Issue(string number, Issuer issuer, Recipient recipient, DateOnly today, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(number);

        var check = CanIssue(issuer, recipient);
        if (check.IsFailure)
        {
            return check;
        }

        Number = number;
        Issuer = issuer;
        Recipient = recipient;
        IssueDate = today;
        DueDate = today.AddDays(PaymentTermDays);
        Status = InvoiceStatus.Issued;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result<PaymentId> RecordPayment(
        decimal amount, DateOnly paidOn, PaymentMethod method, string? reference, DateOnly today, DateTimeOffset now)
    {
        if (Kind != InvoiceKind.Invoice || Status is not (InvoiceStatus.Issued or InvoiceStatus.PartiallyPaid))
        {
            return BillingErrors.NotPayable;
        }

        if (amount <= 0 || Decimals.Exceed(amount, 2))
        {
            return BillingErrors.PaymentAmountInvalid;
        }

        if (amount > AmountDue)
        {
            return BillingErrors.PaymentExceedsAmountDue;
        }

        if (paidOn > today)
        {
            return BillingErrors.PaymentDateInvalid;
        }

        var trimmedReference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim();
        if (trimmedReference?.Length > ReferenceMaxLength)
        {
            return BillingErrors.TooLong("Payment.Reference", "Reference", ReferenceMaxLength);
        }

        var payment = new Payment(PaymentId.New(), TenantId, Id, amount, paidOn, method, trimmedReference, now);
        _payments.Add(payment);
        AmountPaid += amount;
        Status = AmountPaid == TotalGross ? InvoiceStatus.Paid : InvoiceStatus.PartiallyPaid;
        UpdatedAt = now;
        return payment.Id;
    }

    /// <summary>
    /// Reverses an issued invoice without payments: returns the cancellation invoice (number
    /// <paramref name="cancellationNumber"/>, negated lines, same recipient and issuer) and marks this one cancelled.
    /// </summary>
    public Result<Invoice> Cancel(string cancellationNumber, DateOnly today, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cancellationNumber);

        if (Kind != InvoiceKind.Invoice || Status != InvoiceStatus.Issued || _payments.Count > 0)
        {
            return BillingErrors.NotCancellable;
        }

        var cancellation = new Invoice(InvoiceId.New(), TenantId, InvoiceKind.Cancellation, Currency, now)
        {
            Status = InvoiceStatus.Issued,
            Number = cancellationNumber,
            CustomerId = CustomerId,
            Recipient = Recipient,
            Issuer = Issuer,
            IssueDate = today,
            ServiceDate = ServiceDate,
            ServiceEndDate = ServiceEndDate,
            PaymentTermDays = 0,
            DueDate = today,
            VatTreatment = VatTreatment,
            Language = Language,
            BuyerReference = BuyerReference,
            CancelsInvoiceId = Id, // documents name the reversed invoice in their own language
        };
        cancellation._lines.AddRange(_lines.Select(line => line.Reversed(TenantId, cancellation.Id)));
        cancellation.Recalculate();

        Status = InvoiceStatus.Cancelled;
        CancelledByInvoiceId = cancellation.Id;
        UpdatedAt = now;
        return cancellation;
    }

    /// <summary>Runs a change on a draft, then recalculates the totals and records the time of the change.</summary>
    private Result EditDraft(DateTimeOffset now, Func<Result> change)
    {
        if (Status != InvoiceStatus.Draft)
        {
            return BillingErrors.NotDraft;
        }

        var result = change();
        if (result.IsSuccess)
        {
            Recalculate();
            UpdatedAt = now;
        }

        return result;
    }

    private Result CheckVatTreatment(Issuer issuer, Recipient recipient)
    {
        if (issuer.SmallBusiness != (VatTreatment == VatTreatment.SmallBusiness))
        {
            return issuer.SmallBusiness ? BillingErrors.SmallBusinessRequired : BillingErrors.SmallBusinessNotAllowed;
        }

        var recipientInEu = recipient.Country is not null && VatCategories.EuCountries.Contains(recipient.Country);
        switch (VatTreatment)
        {
            case VatTreatment.ReverseCharge or VatTreatment.IntraCommunitySupply:
                if (string.IsNullOrWhiteSpace(issuer.VatId))
                {
                    return BillingErrors.SellerVatIdRequired;
                }

                if (string.IsNullOrWhiteSpace(recipient.VatId))
                {
                    return BillingErrors.BuyerVatIdRequired;
                }

                return recipientInEu && recipient.Country != issuer.Country ? Result.Success() : BillingErrors.EuBusinessRequired;

            case VatTreatment.Export:
                if (string.IsNullOrWhiteSpace(issuer.VatId))
                {
                    return BillingErrors.SellerVatIdRequired;
                }

                return recipientInEu ? BillingErrors.NonEuCustomerRequired : Result.Success();

            default:
                return Result.Success();
        }
    }

    private void Recalculate()
    {
        var groups = InvoiceTotals.TaxGroups(VatTreatment, _lines.Select(line => (line.NetAmount, line.TaxRate)));
        TotalNet = groups.Sum(group => group.Net);
        TotalTax = groups.Sum(group => group.Tax);
        TotalGross = TotalNet + TotalTax;
    }
}
