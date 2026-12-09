using System.Buffers.Text;
using System.Text.Json;

namespace NexusDesk.Http;

/// <summary>Which rows a list endpoint returns, from the <c>status</c> query parameter.</summary>
public enum StatusFilter
{
    Active,
    Archived,
    All,
}

/// <summary>
/// Building blocks shared by all list endpoints (keyset pagination, search, status filter),
/// so every module's lists behave the same way for API clients.
/// </summary>
public static class ListQueries
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
    public const int SearchMaxLength = 100;

    /// <summary>The requested page size, clamped to 1–<see cref="MaxPageSize"/>.</summary>
    public static int PageSize(int? limit) => Math.Clamp(limit ?? DefaultPageSize, 1, MaxPageSize);

    /// <summary>"active" (also when absent), "archived" or "all", case-insensitive; null for anything else.</summary>
    public static StatusFilter? ParseStatus(string? status) =>
        status?.Trim().ToUpperInvariant() switch
        {
            null or "" or "ACTIVE" => StatusFilter.Active,
            "ARCHIVED" => StatusFilter.Archived,
            "ALL" => StatusFilter.All,
            _ => null,
        };

    /// <summary>
    /// A LIKE pattern matching <paramref name="search"/> anywhere, lower-cased to match a lower-cased search column,
    /// with LIKE wildcards in the input escaped (use '\' as escape character). Null when there is nothing to search for.
    /// </summary>
    public static string? ContainsPattern(string? search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return null;
        }

        var term = search.Trim();
        if (term.Length > SearchMaxLength)
        {
            term = term[..SearchMaxLength];
        }

#pragma warning disable CA1308 // Must match PostgreSQL's lower() in the generated search columns.
        var escaped = term.ToLowerInvariant()
#pragma warning restore CA1308
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return "%" + escaped + "%";
    }

    /// <summary>Cursors are opaque to clients: base64url-encoded JSON of the last row's sort key.</summary>
    public static string EncodeCursor<T>(T cursor) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(cursor));

    /// <summary>The decoded cursor, or default when it is not one this API issued.</summary>
    public static T? DecodeCursor<T>(string value)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(Base64Url.DecodeFromChars(value));
        }
        catch (Exception exception) when (exception is FormatException or JsonException)
        {
            return default;
        }
    }
}
