namespace NexusDesk.Http;

/// <summary>Names of rate-limit policies configured by the API host and used by module endpoints.</summary>
public static class RateLimitPolicies
{
    /// <summary>Login and registration: limits password guessing and sign-up abuse per client IP.</summary>
    public const string Authentication = "authentication";

    /// <summary>PDF and XRechnung downloads: rendering costs far more than a normal request. Per user.</summary>
    public const string Documents = "documents";
}
