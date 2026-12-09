using Npgsql;
using NexusDesk.IntegrationTests.Infrastructure;
using NexusDesk.Persistence;

namespace NexusDesk.IntegrationTests;

/// <summary>
/// The second wall between organizations: even raw SQL on the API's own database login sees and writes only the rows
/// of the tenant in the session setting. These tests talk to PostgreSQL directly, without the API's query filters.
/// </summary>
public sealed class RowLevelSecurityTests(PostgresFixture postgres) : IAsyncDisposable
{
    private readonly NexusDeskApiFactory _factory = new(postgres.ConnectionString);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task AppRole_IsNeitherSuperuserNorExemptFromRowLevelSecurity()
    {
        var exempt = await postgres.ScalarAsync<bool>(
            "SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = @role", ("role", DatabaseRoles.App));

        Assert.False(exempt);
    }

    /// <summary>Catches a future table with tenant data whose migration forgot the policy.</summary>
    [Fact]
    public async Task EveryTableWithTenantData_HasRowLevelSecurity()
    {
        var unprotected = await postgres.ScalarAsync<string>("""
            SELECT coalesce(string_agg(c.table_schema || '.' || c.table_name, ', '), '')
            FROM information_schema.columns c
            JOIN pg_class t ON t.relname = c.table_name
            JOIN pg_namespace n ON n.oid = t.relnamespace AND n.nspname = c.table_schema
            WHERE c.column_name = 'tenant_id'
              AND c.table_schema NOT IN ('identity', 'pg_catalog', 'information_schema')
              AND (NOT t.relrowsecurity OR NOT EXISTS (SELECT FROM pg_policies p WHERE p.schemaname = n.nspname AND p.tablename = t.relname))
            """);
        var protectedTables = await postgres.ScalarAsync<long>("SELECT count(*) FROM pg_policies WHERE policyname = 'tenant_isolation'");

        Assert.Equal(string.Empty, unprotected);
        Assert.True(protectedTables >= 10, $"only {protectedTables} tables have a tenant policy");
    }

    [Fact]
    public async Task AppRole_SeesOnlyTheTenantOfItsSession_AndNothingWithoutOne()
    {
        var (aliceTenant, aliceCustomer) = await CustomerOfNewTenantAsync("Alice RLS");
        var (bobTenant, _) = await CustomerOfNewTenantAsync("Bob RLS");
        await using var connection = await OpenAsAppAsync();

        var withoutTenant = await CountAsync(connection, "SELECT count(*) FROM crm.customers");
        await SetTenantAsync(connection, aliceTenant);
        var asAlice = await CountAsync(connection, "SELECT count(*) FROM crm.customers");
        var bobsRowsAsAlice = await CountAsync(connection, $"SELECT count(*) FROM crm.customers WHERE tenant_id = '{bobTenant}'");
        var aliceRowAsAlice = await CountAsync(connection, $"SELECT count(*) FROM crm.customers WHERE id = '{aliceCustomer}'");

        Assert.Equal(0, withoutTenant);
        Assert.Equal(1, asAlice);
        Assert.Equal(0, bobsRowsAsAlice);
        Assert.Equal(1, aliceRowAsAlice);
    }

    [Fact]
    public async Task AppRole_CannotWriteRowsForAnotherTenant()
    {
        var (aliceTenant, _) = await CustomerOfNewTenantAsync("Alice RLS write");
        var (bobTenant, bobCustomer) = await CustomerOfNewTenantAsync("Bob RLS write");
        await using var connection = await OpenAsAppAsync();
        await SetTenantAsync(connection, aliceTenant);

        var insert = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection,
            $"INSERT INTO crm.customer_number_counters (tenant_id, next_value) VALUES ('{bobTenant}', 1)"));
        var updated = await ExecuteAsync(connection, $"UPDATE crm.customers SET name = 'hacked' WHERE id = '{bobCustomer}'");

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, insert.SqlState); // "violates row-level security policy"
        Assert.Equal(0, updated);
        Assert.Equal("Bob RLS write customer", await postgres.ScalarAsync<string>(
            "SELECT name FROM crm.customers WHERE id = @id", ("id", bobCustomer)));
    }

    [Theory]
    [InlineData("DELETE FROM audit.entries")]
    [InlineData("UPDATE audit.entries SET user_name = 'someone else'")]
    [InlineData("UPDATE billing.invoice_documents SET file_name = 'x.pdf'")]
    [InlineData("DELETE FROM billing.payments")]
    [InlineData("DELETE FROM crm.customers")]
    [InlineData("ALTER TABLE crm.customers DISABLE ROW LEVEL SECURITY")]
    [InlineData("DROP TABLE catalog.products")]
    [InlineData("SELECT count(*) FROM crm.__ef_migrations_history")]
    public async Task AppRole_LacksTheRightsItDoesNotNeed(string sql)
    {
        await using var connection = await OpenAsAppAsync();

        var denied = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, sql));

        Assert.True(denied.SqlState is PostgresErrorCodes.InsufficientPrivilege, $"{denied.SqlState}: {denied.MessageText}");
    }

    /// <summary>Registers an organization with one customer through the API; returns their ids.</summary>
    private async Task<(Guid Tenant, Guid Customer)> CustomerOfNewTenantAsync(string organization)
    {
        using var client = await ApiClient.CreateAsync(_factory, Ct);
        var (_, _, me) = await client.RegisterAsync(organization, Ct);
        var customer = await client.CreateCustomerAsync(organization + " customer", Ct);
        return (me.Tenant.Id, customer.Id);
    }

    private async Task<NpgsqlConnection> OpenAsAppAsync()
    {
        var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static Task<int> SetTenantAsync(NpgsqlConnection connection, Guid tenant) =>
        ExecuteAsync(connection, $"SELECT set_config('{DatabaseRoles.TenantSetting}', '{tenant}', false)");

    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(Ct);
    }
}
