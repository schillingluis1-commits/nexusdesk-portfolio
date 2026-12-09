using Microsoft.AspNetCore.Identity;
using NexusDesk.Identity.Core.Application;
using NexusDesk.Identity.Core.Domain;
using NexusDesk.Identity.Infrastructure.Persistence;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Infrastructure.Accounts;

/// <summary>Adapter from the <see cref="IUserAccounts"/> port to ASP.NET Core Identity.</summary>
internal sealed class UserAccounts(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    TimeProvider timeProvider) : IUserAccounts
{
    // A valid hash of a random password: verifying against it costs the same as a real check,
    // so response times don't reveal whether an email is registered.
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), Guid.NewGuid().ToString()));

    public async Task<Result> CreateAsync(UserId id, string email, string password, string displayName, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            Id = id.Value,
            UserName = email,
            Email = email,
            DisplayName = displayName,
            CreatedAt = timeProvider.GetUtcNow(),
        };

        var result = await userManager.CreateAsync(user, password);
        if (result.Succeeded)
        {
            return Result.Success();
        }

        if (result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return IdentityErrors.EmailTaken;
        }

        return IdentityErrors.PasswordRejected(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    public async Task<Result<UserId>> VerifyPasswordAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            userManager.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), DummyHash.Value, password);
            return IdentityErrors.InvalidCredentials;
        }

        // Counts failures and locks the account per IdentityOptions.Lockout.
        var result = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            return new UserId(user.Id);
        }

        return result.IsLockedOut ? IdentityErrors.LockedOut : IdentityErrors.InvalidCredentials;
    }
}
