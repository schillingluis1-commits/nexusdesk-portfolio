using System.Globalization;
using System.Text;

namespace NexusDesk.Identity.Core.Domain;

/// <summary>Builds URL-safe slugs from organization names, e.g. "Müller &amp; Söhne GmbH" → "mueller-soehne-gmbh".</summary>
public static class TenantSlug
{
    public const int MaxLength = 60;
    private const string Fallback = "org";

    public static string FromName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        // German umlauts and ß are transliterated rather than stripped, so "Müller" doesn't become "muller".
        var text = name.Trim().ToLowerInvariant()
            .Replace("ä", "ae", StringComparison.Ordinal)
            .Replace("ö", "oe", StringComparison.Ordinal)
            .Replace("ü", "ue", StringComparison.Ordinal)
            .Replace("ß", "ss", StringComparison.Ordinal)
            .Normalize(NormalizationForm.FormD);

        var slug = new StringBuilder(text.Length);
        var pendingDash = false;
        foreach (var c in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue; // drop accents: é → e
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                if (pendingDash && slug.Length > 0)
                {
                    slug.Append('-');
                }

                slug.Append(c);
                pendingDash = false;
            }
            else
            {
                pendingDash = true;
            }
        }

        var result = slug.Length > MaxLength ? slug.ToString(0, MaxLength).TrimEnd('-') : slug.ToString();
        return result.Length == 0 ? Fallback : result;
    }

    /// <summary>Appends a short random suffix to make a taken slug unique.</summary>
    public static string WithSuffix(string slug)
    {
        ArgumentNullException.ThrowIfNull(slug);
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var maxBase = MaxLength - suffix.Length - 1;
        return $"{(slug.Length > maxBase ? slug[..maxBase].TrimEnd('-') : slug)}-{suffix}";
    }
}
