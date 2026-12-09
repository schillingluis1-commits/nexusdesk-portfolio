namespace NexusDesk.Persistence;

/// <summary>
/// The database roles NexusDesk uses (see docs/architecture.md, Phase 6b):
/// <list type="bullet">
/// <item>The <b>owner</b> (whatever login runs the migrations) owns all schemas and tables. Only migrations use it.</item>
/// <item><see cref="App"/> is what the running API logs in as: it may read and write rows, but not change tables,
/// and PostgreSQL's row-level security limits every tenant-owned table to the tenant in <see cref="TenantSetting"/>.</item>
/// </list>
/// </summary>
public static class DatabaseRoles
{
    /// <summary>Role of the running API. Created by the migrations when missing (without login); operations give it a password.</summary>
    public const string App = "nexusdesk_app";

    /// <summary>Session setting holding the tenant of the current request; read by the row-level security policies.</summary>
    public const string TenantSetting = "app.tenant_id";
}
