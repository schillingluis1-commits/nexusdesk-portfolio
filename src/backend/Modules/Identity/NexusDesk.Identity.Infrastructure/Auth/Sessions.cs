using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using NexusDesk.Http;
using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Infrastructure.Persistence;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Domain;

namespace NexusDesk.Identity.Infrastructure.Auth;

/// <summary>Claim types NexusDesk adds to the session on top of the ASP.NET Core Identity defaults.</summary>
public static class NexusClaimTypes
{
    public const string TenantId = "nexusdesk:tenant_id";

    /// <summary>The role within the current tenant. Uses the standard role claim so RequireRole() works.</summary>
    public const string TenantRole = ClaimTypes.Role;
}

/// <summary>Reads the current user and tenant from the session cookie's claims.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public UserId? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? new UserId(id) : null;

    public string? UserName => Principal?.FindFirstValue(ClaimTypes.Name);

    public TenantId? TenantId =>
        Guid.TryParse(Principal?.FindFirstValue(NexusClaimTypes.TenantId), out var id) ? new TenantId(id) : null;

    private ClaimsPrincipal? Principal =>
        httpContextAccessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user : null;
}

/// <summary>Creates and ends cookie sessions bound to one tenant.</summary>
internal sealed class SessionManager(
    UserManager<ApplicationUser> userManager,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory)
{
    public async Task SignInAsync(HttpContext httpContext, SessionInfo session)
    {
        var user = await userManager.FindByIdAsync(session.UserId.Value.ToString())
            ?? throw new InvalidOperationException($"User {session.UserId} does not exist.");

        // Standard Identity claims (id, name, email, security stamp) + tenant and role.
        var principal = await claimsFactory.CreateAsync(user);
        var identity = (ClaimsIdentity)principal.Identity!;
        identity.AddClaim(new Claim(NexusClaimTypes.TenantId, session.TenantId.ToString()));
        identity.AddClaim(new Claim(NexusClaimTypes.TenantRole, session.Role.ToString()));

        await httpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal, new AuthenticationProperties { IsPersistent = false });

        // Make the rest of this request (and the new CSRF token) see the new user.
        httpContext.User = principal;
        AntiforgeryTokens.Issue(httpContext);
    }

    public static async Task SignOutAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        await httpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        AntiforgeryTokens.Issue(httpContext);
    }

    /// <summary>
    /// Identity periodically re-validates the security stamp and rebuilds the principal from the database,
    /// which would drop our extra claims. This keeps tenant and role on the refreshed principal.
    /// </summary>
    public static Task KeepTenantClaims(SecurityStampRefreshingPrincipalContext context)
    {
        if (context.CurrentPrincipal?.Identity is ClaimsIdentity current && context.NewPrincipal?.Identity is ClaimsIdentity refreshed)
        {
            foreach (var claim in current.FindAll(c => c.Type is NexusClaimTypes.TenantId or NexusClaimTypes.TenantRole))
            {
                refreshed.AddClaim(new Claim(claim.Type, claim.Value));
            }
        }

        return Task.CompletedTask;
    }
}
