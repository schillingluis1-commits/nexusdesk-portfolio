using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Domain;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Application;

public sealed record RegisterTenantCommand(string? OrganizationName, string? DisplayName, string? Email, string? Password);

/// <summary>
/// Sign-up: creates a user account and a new tenant owned by that user, atomically.
/// Either both exist afterwards or neither does.
/// </summary>
public sealed class RegisterTenantHandler(
    IUserAccounts userAccounts,
    ITenantRepository tenants,
    IIdentityUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public const int DisplayNameMaxLength = 100;
    public const int EmailMaxLength = 256;

    public async Task<Result<SessionInfo>> HandleAsync(RegisterTenantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Cheap input checks first, before touching the database.
        var input = Validate(command);
        if (input.IsFailure)
        {
            return input.Error!;
        }

        var email = command.Email!.Trim();
        var displayName = command.DisplayName!.Trim();
        var now = timeProvider.GetUtcNow();
        var userId = UserId.New();

        return await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var tenant = Tenant.Create(command.OrganizationName, await UniqueSlugAsync(command.OrganizationName!, ct), userId, now);
            if (tenant.IsFailure)
            {
                return Result<SessionInfo>.Failure(tenant.Error!);
            }

            var account = await userAccounts.CreateAsync(userId, email, command.Password!, displayName, ct);
            if (account.IsFailure)
            {
                return Result<SessionInfo>.Failure(account.Error!);
            }

            tenants.Add(tenant.Value);
            var saved = await unitOfWork.SaveChangesAsync(ct);
            if (saved.IsFailure)
            {
                return Result<SessionInfo>.Failure(saved.Error!);
            }

            return Result<SessionInfo>.Success(new SessionInfo(userId, tenant.Value.Id, TenantRole.Owner));
        }, cancellationToken);
    }

    private static Result Validate(RegisterTenantCommand command)
    {
        var name = Tenant.ValidateName(command.OrganizationName);
        if (name.IsFailure)
        {
            return name;
        }

        if (string.IsNullOrWhiteSpace(command.DisplayName))
        {
            return IdentityErrors.DisplayNameRequired;
        }

        if (command.DisplayName.Trim().Length > DisplayNameMaxLength)
        {
            return IdentityErrors.DisplayNameTooLong;
        }

        if (!EmailAddress.IsValid(command.Email, EmailMaxLength))
        {
            return IdentityErrors.EmailInvalid;
        }

        // Length and strength rules are enforced by the account store (single source of truth).
        return string.IsNullOrEmpty(command.Password)
            ? IdentityErrors.PasswordRejected("A password is required.")
            : Result.Success();
    }

    private async Task<string> UniqueSlugAsync(string organizationName, CancellationToken cancellationToken)
    {
        var slug = TenantSlug.FromName(organizationName);
        // A concurrent sign-up could still take the same slug; the unique index then rejects the insert.
        return await tenants.SlugExistsAsync(slug, cancellationToken) ? TenantSlug.WithSuffix(slug) : slug;
    }
}
