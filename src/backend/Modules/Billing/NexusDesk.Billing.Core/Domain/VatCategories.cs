namespace NexusDesk.Billing.Core.Domain;

/// <summary>
/// VAT categories as e-invoices (EN 16931, code list UNTDID 5305) name them, and the EU member states that decide
/// which treatments are possible.
/// </summary>
public static class VatCategories
{
    /// <summary>EU member states (ISO 3166-1 alpha-2). Greece is "GR" here; only its VAT IDs start with "EL".</summary>
    public static readonly IReadOnlySet<string> EuCountries = new HashSet<string>(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GR", "HR", "HU",
        "IE", "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK",
    };

    /// <summary>The tax rate actually charged: the line's rate for standard VAT, otherwise none.</summary>
    public static decimal EffectiveRate(VatTreatment treatment, decimal lineRate) =>
        treatment == VatTreatment.Standard ? lineRate : 0m;

    /// <summary>S standard rate, Z zero rated, E exempt (§ 19), AE reverse charge, K intra-EU supply, G export.</summary>
    public static string Code(VatTreatment treatment, decimal effectiveRate) => treatment switch
    {
        VatTreatment.Standard => effectiveRate == 0m ? "Z" : "S",
        VatTreatment.SmallBusiness => "E",
        VatTreatment.ReverseCharge => "AE",
        VatTreatment.IntraCommunitySupply => "K",
        VatTreatment.Export => "G",
        _ => throw new ArgumentOutOfRangeException(nameof(treatment), treatment, null),
    };

    /// <summary>Code from the VATEX list for the exemption reason, where one exists (§ 19 has none).</summary>
    public static string? ExemptionCode(VatTreatment treatment) => treatment switch
    {
        VatTreatment.ReverseCharge => "VATEX-EU-AE",
        VatTreatment.IntraCommunitySupply => "VATEX-EU-IC",
        VatTreatment.Export => "VATEX-EU-G",
        _ => null,
    };
}
