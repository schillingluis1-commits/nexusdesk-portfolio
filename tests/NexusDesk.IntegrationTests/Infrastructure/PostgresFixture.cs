using NexusDesk.Persistence;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(NexusDesk.IntegrationTests.Infrastructure.PostgresFixture))]

namespace NexusDesk.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL container for the whole test assembly (same major version as production), migrated once.
/// Starting a container per test class would multiply run time for no isolation benefit;
/// tests isolate data by creating their own tenants with unique emails instead.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18-alpine").Build();

    /// <summary>Test-only password of the API's restricted login.</summary>
    private const string AppPassword = "app-test-only";

    /// <summary>
    /// What the API connects with: the restricted role nexusdesk_app, as in production. Row-level security applies,
    /// so the whole test suite also proves that the API works with exactly the rights the migrations grant.
    /// </summary>
    public string ConnectionString => new NpgsqlConnectionStringBuilder(OwnerConnectionString)
    {
        Username = DatabaseRoles.App,
        Password = AppPassword,
    }.ConnectionString;

    /// <summary>The database owner (superuser in the container): runs migrations and test assertions across tenants.</summary>
    public string OwnerConnectionString => _container.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        // Operations create the API's login before the first migration (see docker/postgres/init/02-app-role.sh).
        await ExecuteAsOwnerAsync($"CREATE ROLE {DatabaseRoles.App} LOGIN PASSWORD '{AppPassword}'");

        // Migrate exactly once, before any test runs. Test factories don't migrate, so parallel
        // test classes never race on schema creation.
        await using var migrator = new NexusDeskApiFactory(ConnectionString, new Dictionary<string, string>
        {
            ["Database:MigrateOnStartup"] = "true",
            ["ConnectionStrings:PostgresMigrations"] = OwnerConnectionString,
        });
        using var _ = migrator.CreateClient();
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    /// <summary>Runs a scalar SQL query as the owner (sees every tenant), for assertions about what is (not) in the database.</summary>
    public async Task<T?> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var dataSource = NpgsqlDataSource.Create(OwnerConnectionString);
        await using var command = dataSource.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T?)await command.ExecuteScalarAsync();
    }

    private async Task ExecuteAsOwnerAsync(string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(OwnerConnectionString);
        await using var command = dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync();
    }
}
