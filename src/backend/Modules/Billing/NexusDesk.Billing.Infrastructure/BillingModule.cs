using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NexusDesk.Billing.Core.Application;
using NexusDesk.Billing.Infrastructure.Documents;
using NexusDesk.Billing.Infrastructure.Endpoints;
using NexusDesk.Billing.Infrastructure.Persistence;
using NexusDesk.Persistence;
using Npgsql;

namespace NexusDesk.Billing.Infrastructure;

/// <summary>
/// Registers the Billing module. Needs <see cref="SharedKernel.Application.ICurrentUser"/> and the Contracts
/// implementations of Identity, CRM and Catalog (registered by those modules).
/// </summary>
public static class BillingModule
{
    public static IServiceCollection AddBillingModule(this IServiceCollection services)
    {
        services.AddNexusPersistence();
        services.AddDbContext<BillingDbContext>((sp, options) =>
        {
            ConfigureDbContext(options, sp.GetRequiredService<NpgsqlDataSource>());
            options.UseNexusInterceptors(sp); // tenant for row-level security + audit log
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<IInvoiceNumbers, InvoiceNumbers>();
        services.AddScoped<IBillingUnitOfWork, BillingUnitOfWork>();
        services.AddScoped<InvoiceCommands>();
        services.AddScoped<BillingQueries>();
        services.AddScoped<InvoiceDocuments>();

        // PDF library license (see Directory.Packages.props): Community, valid while revenue is under USD 1M.
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

        return services;
    }

    /// <summary>Applies pending migrations of the Billing schema, as the database owner.</summary>
    public static Task MigrateBillingDatabaseAsync(
        this IServiceProvider services, string ownerConnectionString, CancellationToken cancellationToken = default) =>
        services.MigrateAsync<BillingDbContext>(ownerConnectionString, cancellationToken);

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", BillingDbContext.Schema))
            .UseSnakeCaseNamingConvention();

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", BillingDbContext.Schema))
            .UseSnakeCaseNamingConvention();
}
