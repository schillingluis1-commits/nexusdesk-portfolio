using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace NexusDesk.Http;

/// <summary>
/// CSRF protection for the cookie-authenticated SPA ("double submit" with ASP.NET Core Antiforgery).
/// The server writes a JS-readable XSRF-TOKEN cookie; Angular's HttpClient copies it into the
/// X-XSRF-TOKEN header on every state-changing request; <see cref="ValidateAntiforgeryFilter"/> checks it.
/// The token is bound to the signed-in user, so it is re-issued whenever the session changes.
/// </summary>
public static class AntiforgeryTokens
{
    /// <summary>Cookie Angular reads (Angular's default name).</summary>
    public const string CookieName = "XSRF-TOKEN";

    /// <summary>Header Angular sends (Angular's default name).</summary>
    public const string HeaderName = "X-XSRF-TOKEN";

    /// <summary>HttpOnly cookie holding the antiforgery cookie token (never readable by JS).</summary>
    public const string InternalCookieName = "nexusdesk.af";

    /// <summary>Issues a fresh request token for the current <see cref="HttpContext.User"/>.</summary>
    public static void Issue(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var antiforgery = httpContext.RequestServices.GetRequiredService<IAntiforgery>();
        var tokens = antiforgery.GetAndStoreTokens(httpContext);

        httpContext.Response.Cookies.Append(CookieName, tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false, // must be readable by the SPA
            SameSite = SameSiteMode.Strict,
            Secure = httpContext.Request.IsHttps,
            Path = "/",
        });
    }
}

/// <summary>Rejects state-changing requests without a valid anti-forgery token.</summary>
public sealed class ValidateAntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        var request = context.HttpContext.Request;
        var isSafeMethod = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)
            || HttpMethods.IsOptions(request.Method) || HttpMethods.IsTrace(request.Method);

        if (!isSafeMethod && !await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Missing or invalid anti-forgery token.",
                detail: $"Send the {AntiforgeryTokens.CookieName} cookie value in the {AntiforgeryTokens.HeaderName} header.",
                extensions: new Dictionary<string, object?> { ["code"] = "Http.Antiforgery" });
        }

        return await next(context);
    }
}
