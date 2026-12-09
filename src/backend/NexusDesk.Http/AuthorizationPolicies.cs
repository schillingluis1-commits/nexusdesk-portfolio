namespace NexusDesk.Http;

/// <summary>Names of authorization policies configured by the Identity module and used by every module's endpoints.</summary>
public static class AuthorizationPolicies
{
    /// <summary>Owners and admins of the current organization: company settings and the audit log. Members get 403.</summary>
    public const string ManageOrganization = "ManageOrganization";
}
