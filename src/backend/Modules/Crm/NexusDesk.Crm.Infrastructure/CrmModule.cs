using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NexusDesk.Crm.Core.Application;
using NexusDesk.Crm.Infrastructure.Endpoints;
using NexusDesk.Crm.Infrastructure.Persistence;
using NexusDesk.Persistence;
using Npgsql;

namespace NexusDesk.Crm.Infrastructure;

/// <summary>Registers the CRM module. Needs <see cref="SharedKernel.Application.ICurrentUser"/> (from the Identity module).</summary>
public static class CrmModule
{
    public static IServiceCollection AddCrmModule(this IServiceCollection services)
    {
        services.AddNexusPersistence();
        services.AddDbContext<CrmDbContext>((sp, options) =>
        {
            ConfigureDbContext(options, sp.GetRequiredService<NpgsqlDataSource>());
            options.UseNexusInterceptors(sp); // tenant for row-level security + audit log
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<ICustomerNumbers, CustomerNumbers>();
        services.AddScoped<ICrmUnitOfWork, CrmUnitOfWork>();
        services.AddScoped<CustomerCommands>();
        services.AddScoped<CrmQueries>();
        services.AddScoped<Contracts.ICustomerDirectory, CustomerDirectory>();

        return services;
    }

    /// <summary>Applies pending migrations of the CRM schema, as the database owner.</summary>
    public static Task MigrateCrmDatabaseAsync(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default) =>
        services.MigrateAsync<CrmDbContext>(ownerConnectionString, cancellationToken);

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CrmDbContext.Schema))
            .UseSnakeCaseNamingConvention();

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CrmDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
