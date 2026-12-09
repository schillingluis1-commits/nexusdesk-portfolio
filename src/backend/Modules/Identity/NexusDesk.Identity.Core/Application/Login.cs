using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Application;

public sealed record LoginCommand(string? Email, string? Password);

/// <summary>Verifies credentials and decides which tenant the new session works in.</summary>
public sealed class LoginHandler(IUserAccounts userAccounts, ITenantRepository tenants)
{
    public async Task<Result<SessionInfo>> HandleAsync(LoginCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.Email) || string.IsNullOrEmpty(command.Password))
        {
            return IdentityErrors.InvalidCredentials;
        }

        var user = await userAccounts.VerifyPasswordAsync(command.Email.Trim(), command.Password, cancellationToken);
        if (user.IsFailure)
        {
            return user.Error!;
        }

        // MVP: a user works in the tenant they joined first. A tenant switcher comes with invitations.
        var memberships = await tenants.GetMembershipsOfUserAsync(user.Value, cancellationToken);
        if (memberships.Count == 0)
        {
            return IdentityErrors.NoMembership;
        }

        var membership = memberships[0];
        return new SessionInfo(membership.UserId, membership.TenantId, membership.Role);
    }
}
