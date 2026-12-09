namespace NexusDesk.SharedKernel.Domain;

/// <summary>
/// Units of measure as UN/ECE Recommendation 20 codes, the code list e-invoices (EN 16931, XRechnung, ZUGFeRD)
/// require. A fixed list instead of free text, so every product can later be invoiced electronically as is.
/// Shared by Catalog (products) and Billing (invoice lines). Display names live in the frontend.
/// </summary>
public static class UnitCodes
{
    public const string Piece = "H87";

    /// <summary>Allowed codes. Extending the list needs a migration (the database checks it too).</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Piece,
        "HUR", // hour
        "DAY", // day
        "WEE", // week
        "MON", // month
        "ANN", // year
        "KGM", // kilogram
        "MTR", // metre
        "MTK", // square metre
        "LTR", // litre
        "KWH", // kilowatt hour
        "LS",  // lump sum
    ];

    public static bool IsKnown(string code) => All.Contains(code, StringComparer.Ordinal);
}
