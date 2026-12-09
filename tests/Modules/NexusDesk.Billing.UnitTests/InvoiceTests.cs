using NexusDesk.Billing.Core.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Billing.UnitTests;

public class InvoiceTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddHours(1);

    [Fact]
    public void NewDraft_HasNoNumber_AndDefaultTerms()
    {
        var invoice = TestData.Draft();

        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
        Assert.Equal(InvoiceKind.Invoice, invoice.Kind);
        Assert.Null(invoice.Number);
        Assert.Equal(14, invoice.PaymentTermDays);
        Assert.Equal(0m, invoice.TotalGross);
    }

    [Fact]
    public void Totals_RoundEachLine_ThenTaxPerRate()
    {
        var invoice = TestData.Draft();

        invoice.AddLine(null, TestData.Line(quantity: 3m, price: 0.333m, taxRate: 19m), TestData.Now);    // 0.999 → 1.00
        invoice.AddLine(null, TestData.Line(quantity: 1m, price: 10.05m, taxRate: 19m), TestData.Now);    // 10.05
        invoice.AddLine(null, TestData.Line(quantity: 2.5m, price: 4.99m, taxRate: 7m), TestData.Now);    // 12.475 → 12.48
        invoice.AddLine(null, TestData.Line(quantity: 1m, price: -2m, taxRate: 19m, description: "Discount"), TestData.Now);

        // 19 %: 1.00 + 10.05 − 2.00 = 9.05 → tax 1.7195 → 1.72;  7 %: 12.48 → tax 0.8736 → 0.87
        Assert.Equal([1.00m, 10.05m, 12.48m, -2.00m], invoice.Lines.Select(l => l.NetAmount));
        Assert.Equal(21.53m, invoice.TotalNet);
        Assert.Equal(2.59m, invoice.TotalTax);
        Assert.Equal(24.12m, invoice.TotalGross);
    }

    [Fact]
    public void TaxGroups_AreListedPerRate_HighestFirst()
    {
        var groups = InvoiceTotals.TaxGroups(VatTreatment.Standard, [(100m, 7m), (50m, 19m), (25m, 7.00m), (10m, 0m)]);

        Assert.Equal(
            [new TaxGroup("S", 19m, 50m, 9.50m), new TaxGroup("S", 7m, 125m, 8.75m), new TaxGroup("Z", 0m, 10m, 0m)],
            groups);
    }

    [Fact]
    public void MidpointAmounts_RoundAwayFromZero()
    {
        Assert.Equal(0.13m, InvoiceTotals.RoundCents(0.125m));
        Assert.Equal(-0.13m, InvoiceTotals.RoundCents(-0.125m));
    }

    [Fact]
    public void Lines_CanBeUpdatedAndRemoved_KeepingPositionsGapless()
    {
        var invoice = TestData.Draft();
        var first = invoice.AddLine(null, TestData.Line(description: "First"), TestData.Now).Value;
        invoice.AddLine(null, TestData.Line(description: "Second"), TestData.Now);
        invoice.AddLine(null, TestData.Line(description: "Third"), TestData.Now);

        invoice.UpdateLine(first, TestData.Line(quantity: 2m, description: "First, twice"), Later);
        var second = invoice.Lines.Single(l => l.Description == "Second").Id;
        invoice.RemoveLine(second, Later);

        Assert.Equal([("First, twice", 1), ("Third", 2)], invoice.Lines.Select(l => (l.Description, l.Position)));
        Assert.Equal(300m, invoice.TotalNet);
        Assert.Equal(Later, invoice.UpdatedAt);
        Assert.Equal(BillingErrors.LineNotFound, invoice.RemoveLine(second, Later).Error);
    }

    [Fact]
    public void ServicePeriod_MustNotEndBeforeItStarts()
    {
        var invoice = TestData.Draft();

        var result = invoice.UpdateDraft(invoice.CustomerId, TestData.Recipient, TestData.Today, TestData.Today.AddDays(-1), 14, null, VatTreatment.Standard, "de", null, Later);

        Assert.Equal(BillingErrors.ServicePeriodInvalid, result.Error);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public void PaymentTerm_IsLimited(int days) =>
        Assert.Equal(BillingErrors.PaymentTermInvalid, TestData.Draft().UpdateDraft(Guid.NewGuid(), TestData.Recipient, null, null, days, null, VatTreatment.Standard, "de", null, Later).Error);

    [Fact]
    public void Issue_AssignsNumber_FreezesData_AndSetsDueDate()
    {
        var invoice = TestData.IssuableDraft();
        var current = TestData.Recipient with { Name = "Acme AG" };

        var result = invoice.Issue("RE-2026-00007", TestData.Issuer, current, TestData.Today, Later);

        Assert.True(result.IsSuccess);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal("RE-2026-00007", invoice.Number);
        Assert.Equal("Acme AG", invoice.Recipient.Name); // the recipient as of issuing
        Assert.Equal(TestData.Issuer, invoice.Issuer);
        Assert.Equal(TestData.Today, invoice.IssueDate);
        Assert.Equal(TestData.Today.AddDays(14), invoice.DueDate);
        Assert.Equal(119m, invoice.AmountDue);
    }

    [Fact]
    public void IssuedInvoices_AreFinal()
    {
        var invoice = TestData.Issued();

        Assert.Equal(BillingErrors.NotDraft, invoice.AddLine(null, TestData.Line(), Later).Error);
        Assert.Equal(BillingErrors.NotDraft, invoice.UpdateLine(invoice.Lines[0].Id, TestData.Line(), Later).Error);
        Assert.Equal(BillingErrors.NotDraft, invoice.RemoveLine(invoice.Lines[0].Id, Later).Error);
        Assert.Equal(BillingErrors.NotDraft, invoice.UpdateDraft(invoice.CustomerId, TestData.Recipient, null, null, 14, null, VatTreatment.Standard, "de", null, Later).Error);
        Assert.Equal(BillingErrors.NotDraft, invoice.Issue("RE-2026-00002", TestData.Issuer, TestData.Recipient, TestData.Today, Later).Error);
    }

    [Fact]
    public void Issue_RequiresLines_AServiceDate_APositiveTotal_AndCompleteParties()
    {
        var empty = TestData.Draft();
        Assert.Equal(BillingErrors.NoLines, empty.CanIssue(TestData.Issuer, TestData.Recipient).Error);

        var noServiceDate = TestData.Draft();
        noServiceDate.AddLine(null, TestData.Line(), TestData.Now);
        Assert.Equal(BillingErrors.ServiceDateRequired, noServiceDate.CanIssue(TestData.Issuer, TestData.Recipient).Error);

        var onlyDiscount = TestData.Draft();
        onlyDiscount.AddLine(null, TestData.Line(price: -5m), TestData.Now);
        Assert.Equal(BillingErrors.TotalNotPositive, onlyDiscount.CanIssue(TestData.Issuer, TestData.Recipient).Error);

        var draft = TestData.IssuableDraft();
        Assert.Equal(BillingErrors.RecipientIncomplete, draft.CanIssue(TestData.Issuer, TestData.Recipient with { Street = null }).Error);
        Assert.Equal(BillingErrors.CompanyIncomplete, draft.CanIssue(TestData.Issuer with { VatId = null }, TestData.Recipient).Error);
        Assert.True(draft.CanIssue(TestData.Issuer with { VatId = null, TaxNumber = "22/815/08151" }, TestData.Recipient).IsSuccess);
    }

    [Fact]
    public void Payments_MoveTheInvoiceToPartiallyPaid_ThenPaid()
    {
        var invoice = TestData.Issued();

        invoice.RecordPayment(100m, TestData.Today, PaymentMethod.BankTransfer, " SEPA 123 ", TestData.Today, Later);
        Assert.Equal(InvoiceStatus.PartiallyPaid, invoice.Status);
        Assert.Equal(19m, invoice.AmountDue);
        Assert.Equal("SEPA 123", invoice.Payments[0].Reference);

        invoice.RecordPayment(19m, TestData.Today, PaymentMethod.Cash, null, TestData.Today, Later);
        Assert.Equal(InvoiceStatus.Paid, invoice.Status);
        Assert.Equal(0m, invoice.AmountDue);
        Assert.Equal(BillingErrors.NotPayable, invoice.RecordPayment(1m, TestData.Today, PaymentMethod.Cash, null, TestData.Today, Later).Error);
    }

    [Fact]
    public void Payments_AreValidated()
    {
        var invoice = TestData.Issued();
        Result Pay(decimal amount, DateOnly? paidOn = null) =>
            invoice.RecordPayment(amount, paidOn ?? TestData.Today, PaymentMethod.Cash, null, TestData.Today, Later);

        Assert.Equal(BillingErrors.PaymentAmountInvalid, Pay(0m).Error);
        Assert.Equal(BillingErrors.PaymentAmountInvalid, Pay(1.001m).Error);
        Assert.Equal(BillingErrors.PaymentExceedsAmountDue, Pay(119.01m).Error);
        Assert.Equal(BillingErrors.PaymentDateInvalid, Pay(1m, TestData.Today.AddDays(1)).Error);
        Assert.Equal(BillingErrors.NotPayable, TestData.IssuableDraft()
            .RecordPayment(1m, TestData.Today, PaymentMethod.Cash, null, TestData.Today, Later).Error);
    }

    [Fact]
    public void Cancel_CreatesANegatedCancellationInvoice_AndMarksTheOriginal()
    {
        var invoice = TestData.Issued();

        var cancellation = invoice.Cancel("RE-2026-00002", TestData.Today.AddDays(3), Later).Value;

        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal(cancellation.Id, invoice.CancelledByInvoiceId);
        Assert.Equal(0m, invoice.AmountDue);

        Assert.Equal(InvoiceKind.Cancellation, cancellation.Kind);
        Assert.Equal(InvoiceStatus.Issued, cancellation.Status);
        Assert.Equal("RE-2026-00002", cancellation.Number);
        Assert.Equal(invoice.Id, cancellation.CancelsInvoiceId);
        Assert.Equal(invoice.Recipient, cancellation.Recipient);
        Assert.Equal(invoice.Issuer, cancellation.Issuer);
        Assert.Equal(TestData.Today.AddDays(3), cancellation.IssueDate);
        Assert.Equal(-1m, Assert.Single(cancellation.Lines).Quantity);
        Assert.Equal(-100m, cancellation.TotalNet);
        Assert.Equal(-119m, cancellation.TotalGross);
        Assert.Equal(0m, cancellation.AmountDue);
        Assert.Equal(invoice.VatTreatment, cancellation.VatTreatment);
        Assert.Equal(invoice.Language, cancellation.Language);
        Assert.Null(cancellation.Notes); // documents name the reversed invoice in their own language
    }

    [Fact]
    public void OnlyUnpaidIssuedInvoices_CanBeCancelled()
    {
        var paid = TestData.Issued();
        paid.RecordPayment(10m, TestData.Today, PaymentMethod.Cash, null, TestData.Today, Later);
        var cancelled = TestData.Issued();
        var cancellation = cancelled.Cancel("RE-2026-00002", TestData.Today, Later).Value;

        Assert.Equal(BillingErrors.NotCancellable, TestData.IssuableDraft().Cancel("X", TestData.Today, Later).Error);
        Assert.Equal(BillingErrors.NotCancellable, paid.Cancel("X", TestData.Today, Later).Error);
        Assert.Equal(BillingErrors.NotCancellable, cancelled.Cancel("X", TestData.Today, Later).Error);
        Assert.Equal(BillingErrors.NotCancellable, cancellation.Cancel("X", TestData.Today, Later).Error);
    }

    [Fact]
    public void LineLimit_IsEnforced()
    {
        var invoice = TestData.Draft();
        for (var i = 0; i < Invoice.MaxLines; i++)
        {
            invoice.AddLine(null, TestData.Line(), TestData.Now);
        }

        Assert.Equal(BillingErrors.LineLimitReached, invoice.AddLine(null, TestData.Line(), TestData.Now).Error);
    }
}
