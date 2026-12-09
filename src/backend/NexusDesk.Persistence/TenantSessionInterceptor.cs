using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NexusDesk.SharedKernel.Application;

namespace NexusDesk.Persistence;

/// <summary>
/// Tells PostgreSQL which tenant the current request works for, every time EF Core opens a connection.
/// The row-level security policies compare each row's tenant_id with this setting, so even a query that forgot
/// its tenant filter can't see or change another tenant's rows. Anonymous requests set an empty value: no rows.
/// </summary>
/// <remarks>
/// The setting is session-wide (not transaction-local) because EF Core runs most queries without a transaction.
/// It can't leak into another request: it is set again on every open, and Npgsql resets pooled connections.
/// Costs one extra round trip per opened connection.
/// </remarks>
public sealed class TenantSessionInterceptor(ICurrentUser currentUser) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateCommand(DbConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var command = connection.CreateCommand();
        command.CommandText = $"SELECT set_config('{DatabaseRoles.TenantSetting}', @tenant_id, false)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "tenant_id";
        parameter.Value = currentUser.TenantId?.Value.ToString() ?? string.Empty;
        command.Parameters.Add(parameter);
        return command;
    }
}
