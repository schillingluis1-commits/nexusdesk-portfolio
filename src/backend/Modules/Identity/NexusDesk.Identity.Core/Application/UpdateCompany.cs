using NexusDesk.Identity.Core.Domain;
using NexusDesk.SharedKernel.Application;
using NexusDesk.SharedKernel.Results;

namespace NexusDesk.Identity.Core.Application;

public sealed record UpdateCompanyCommand(
    string? Name, string? Street, string? PostalCode, string? City, string? Country, string? VatId, string? TaxNumber,
    string? Email, string? Phone, string? Iban, string? Bic, string? BankName, bool SmallBusiness = false);

/// <summary>Replaces the current organization's name and company details. Who may do this is decided by the endpoint (owners and admins).</summary>
public sealed class UpdateCompanyHandler(ITenantRepository tenants, IIdentityUnitOfWork unitOfWork, ICurrentUser currentUser)
{
    public async Task<Result> HandleAsync(UpdateCompanyCommand command, uint expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var name = Tenant.ValidateName(command.Name);
        if (name.IsFailure)
        {
            return name;
        }

        var company = CompanyProfile.Create(
            command.Street, command.PostalCode, command.City, command.Country, command.VatId, command.TaxNumber,
            command.Email, command.Phone, command.Iban, command.Bic, command.BankName, command.SmallBusiness);
        if (company.IsFailure)
        {
            return company.Error!;
        }

        var tenantId = currentUser.TenantId ?? throw new InvalidOperationException("No tenant in the current session.");
        var tenant = await tenants.GetForUpdateAsync(tenantId, expectedVersion, cancellationToken);
        if (tenant.IsFailure)
        {
            return tenant.Error!;
        }

        var updated = tenant.Value.UpdateCompany(command.Name, company.Value);
        return updated.IsFailure ? updated : await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
