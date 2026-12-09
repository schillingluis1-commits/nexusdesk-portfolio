using Microsoft.AspNetCore.Identity;

namespace NexusDesk.Identity.Infrastructure.Persistence;

/// <summary>
/// The login account, managed by ASP.NET Core Identity (password hash, lockout, security stamp).
/// An infrastructure type: the domain only knows <c>UserId</c>.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
