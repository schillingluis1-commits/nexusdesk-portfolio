using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NexusDesk.Catalog.Core.Application;
using NexusDesk.Catalog.Infrastructure.Endpoints;
using NexusDesk.Catalog.Infrastructure.Persistence;
using NexusDesk.Persistence;
using Npgsql;

namespace NexusDesk.Catalog.Infrastructure;

/// <summary>Registers the Catalog module. Needs <see cref="SharedKernel.Application.ICurrentUser"/> (from the Identity module).</summary>
public static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services)
    {
        services.AddNexusPersistence();
        services.AddDbContext<CatalogDbContext>((sp, options) =>
        {
            ConfigureDbContext(options, sp.GetRequiredService<NpgsqlDataSource>());
            options.UseNexusInterceptors(sp); // tenant for row-level security + audit log
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<ICatalogUnitOfWork, CatalogUnitOfWork>();
        services.AddScoped<ProductCommands>();
        services.AddScoped<CatalogQueries>();
        services.AddScoped<Contracts.IProductCatalog, ProductCatalog>();

        return services;
    }

    /// <summary>Applies pending migrations of the Catalog schema, as the database owner.</summary>
    public static Task MigrateCatalogDatabaseAsync(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default) =>
        services.MigrateAsync<CatalogDbContext>(ownerConnectionString, cancellationToken);

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CatalogDbContext.Schema))
            .UseSnakeCaseNamingConvention();

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", CatalogDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
