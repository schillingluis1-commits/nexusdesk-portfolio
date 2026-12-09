using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace NexusDesk.Http;

/// <summary>
/// Optimistic concurrency over HTTP (RFC 9110): responses carry the entity version as a strong ETag,
/// clients send it back in If-Match, and an outdated version is answered with 412.
/// </summary>
public static class EntityTags
{
    public static string Format(uint version) => string.Create(CultureInfo.InvariantCulture, $"\"{version}\"");

    public static void Set(HttpResponse response, uint version)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Headers.ETag = Format(version);
    }

    /// <summary>
    /// Reads If-Match. Returns null when the header is absent or "*" (no specific version expected).
    /// A malformed tag returns <see cref="uint.MaxValue"/>, a version that never matches, so the request fails with 412.
    /// </summary>
    public static uint? ParseIfMatch(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || header.Trim() == "*")
        {
            return null;
        }

        var tag = header.Trim();
        if (tag.StartsWith("W/", StringComparison.Ordinal))
        {
            tag = tag[2..];
        }

        return uint.TryParse(tag.Trim('"'), NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : uint.MaxValue;
    }

    /// <summary>428: the endpoint only accepts changes that state which version they are based on.</summary>
    public static ProblemHttpResult IfMatchRequired() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status428PreconditionRequired,
            title: "A version is required.",
            detail: "Send the If-Match header with the ETag you received when you loaded the data.",
            extensions: new Dictionary<string, object?> { ["code"] = "Http.IfMatch.Required" });
}
