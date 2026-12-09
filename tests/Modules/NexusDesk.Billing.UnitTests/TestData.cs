using NexusDesk.Billing.Core.Domain;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Billing.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 12, 8);

    public static readonly Recipient Recipient = new("C-00001", "Acme GmbH", null, "Hauptstr. 1", "10115", "Berlin", "DE");

    public static readonly Issuer Issuer = new(
        "NexusDesk Demo GmbH", "Marktplatz 2", "20095", "Hamburg", "DE", "DE123456789", null, null, null, null, null, null);

    public static LineDetails Line(decimal quantity = 1m, decimal price = 100m, decimal taxRate = 19m, string description = "Consulting") =>
        LineDetails.Create(description, quantity, "HUR", price, taxRate).Value;

    public static Invoice Draft() => Invoice.CreateDraft(TenantId.New(), "EUR", Guid.NewGuid(), Recipient, "de", smallBusiness: false, Now);

    /// <summary>A draft with one line (100 € net + 19 %) and a service date: ready to issue.</summary>
    public static Invoice IssuableDraft()
    {
        var invoice = Draft();
        invoice.AddLine(null, Line(), Now);
        invoice.UpdateDraft(invoice.CustomerId, Recipient, Today, null, 14, null, VatTreatment.Standard, "de", null, Now);
        return invoice;
    }

    public static Invoice Issued()
    {
        var invoice = IssuableDraft();
        invoice.Issue("RE-2026-00001", Issuer, Recipient, Today, Now);
        return invoice;
    }
}
