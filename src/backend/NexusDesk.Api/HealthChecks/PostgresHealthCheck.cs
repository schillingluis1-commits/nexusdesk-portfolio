using System.Data.Common;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace NexusDesk.Api.HealthChecks;

internal static class HealthTags
{
    public const string Ready = "ready";
}

/// <summary>
/// Readiness check: opens a pooled connection and runs a trivial query.
/// Written in-house (a few lines) instead of adding a third-party health-check package.
/// </summary>
internal sealed class PostgresHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var command = dataSource.CreateCommand("SELECT 1");
            await command.ExecuteScalarAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (DbException ex)
        {
            // Report, don't leak: the exception is logged by the health check service, not returned to the client.
            return new HealthCheckResult(context.Registration.FailureStatus, "PostgreSQL is unreachable.", ex);
        }
    }
}
