using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NexusDesk.Audit.Infrastructure.Endpoints;
using NexusDesk.Audit.Infrastructure.Persistence;
using NexusDesk.Persistence;
using NexusDesk.Persistence.Auditing;
using Npgsql;

namespace NexusDesk.Audit.Infrastructure;

/// <summary>Registers the Audit module. Needs <see cref="SharedKernel.Application.ICurrentUser"/> (from the Identity module).</summary>
public static class AuditModule
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services)
    {
        services.AddNexusPersistence();
        services.AddDbContext<AuditDbContext>((sp, options) =>
            ConfigureDbContext(options, sp.GetRequiredService<NpgsqlDataSource>()).UseNexusInterceptors(sp));
        services.AddScoped<AuditQueries>();
        return services;
    }

    /// <summary>Applies pending migrations of the audit schema, as the database owner.</summary>
    public static Task MigrateAuditDatabaseAsync(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default) =>
        services.MigrateAsync<AuditDbContext>(ownerConnectionString, cancellationToken);

    internal static DbContextOptionsBuilder ConfigureDbContext(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AuditLogModel.Schema))
            .UseSnakeCaseNamingConvention();

    internal static DbContextOptionsBuilder ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AuditLogModel.Schema))
            .UseSnakeCaseNamingConvention();
}
