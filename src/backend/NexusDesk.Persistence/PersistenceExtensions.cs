using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NexusDesk.Persistence.Auditing;
using Npgsql;

namespace NexusDesk.Persistence;

public static class PersistenceExtensions
{
    /// <summary>Registers the interceptors every module DbContext uses. Safe to call once per module.</summary>
    public static IServiceCollection AddNexusPersistence(this IServiceCollection services)
    {
        services.AddScoped<TenantSessionInterceptor>();
        services.AddScoped<AuditInterceptor>();
        return services;
    }

    /// <summary>
    /// Adds the request's database session (tenant for row-level security) and the audit log writer to a DbContext.
    /// <paramref name="services"/> is the request scope that AddDbContext's options callback receives.
    /// </summary>
    public static DbContextOptionsBuilder UseNexusInterceptors(this DbContextOptionsBuilder options, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.AddInterceptors(
            services.GetRequiredService<TenantSessionInterceptor>(),
            services.GetRequiredService<AuditInterceptor>());
    }

    /// <summary>
    /// Applies the pending migrations of <typeparamref name="TContext"/> as the database owner. The running API logs in
    /// as <see cref="DatabaseRoles.App"/>, which may not change tables, so migrations get their own connection string.
    /// </summary>
    public static async Task MigrateAsync<TContext>(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default)
        where TContext : DbContext
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        db.Database.SetDbConnection(connection);
        await db.Database.MigrateAsync(cancellationToken);
    }
}
