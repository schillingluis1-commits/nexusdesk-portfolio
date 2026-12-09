namespace NexusDesk.Billing.Core.Domain;

/// <summary>Net and tax amount of one VAT category and rate on an invoice.</summary>
public sealed record TaxGroup(string Category, decimal Rate, decimal Net, decimal Tax);

/// <summary>
/// How invoice amounts are calculated, in one place for the domain, the read side and the documents:
/// each line's net amount is rounded to cents; tax is calculated per tax rate on the sum of its lines' net
/// amounts and rounded to cents (commercial rounding, half away from zero) – the usual German practice,
/// and the method EN 16931 e-invoices use. Treatments other than standard VAT charge no tax.
/// </summary>
public static class InvoiceTotals
{
    public static decimal RoundCents(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    public static IReadOnlyList<TaxGroup> TaxGroups(VatTreatment treatment, IEnumerable<(decimal NetAmount, decimal TaxRate)> lines) =>
        lines
            .GroupBy(line => VatCategories.EffectiveRate(treatment, line.TaxRate))
            .OrderByDescending(group => group.Key)
            .Select(group =>
            {
                var net = group.Sum(line => line.NetAmount);
                return new TaxGroup(VatCategories.Code(treatment, group.Key), group.Key, net, RoundCents(net * group.Key / 100m));
            })
            .ToList();
}
