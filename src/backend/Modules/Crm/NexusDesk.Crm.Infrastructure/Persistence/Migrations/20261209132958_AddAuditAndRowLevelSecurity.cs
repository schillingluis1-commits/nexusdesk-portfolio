using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Crm.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditAndRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Phase 6b: the API logs in as the restricted role nexusdesk_app (see NexusDesk.Persistence.DatabaseRoles).
            // The role is created here when missing (without login); operations give it a login and password.
            // Rights are granted table by table, so a new table is unreachable until a migration grants it.
            // Customers are archived, never deleted; contacts can be removed.
            // Row-level security: each row is visible and writable only when its tenant_id is the request's tenant
            // (set per connection by TenantSessionInterceptor). No tenant set: no rows. Applies to nexusdesk_app; the
            // owner (migrations) is exempt, so data migrations still see every tenant.
            migrationBuilder.Sql(@"DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'nexusdesk_app') THEN
        CREATE ROLE nexusdesk_app NOLOGIN;
    END IF;
END
$$;
GRANT USAGE ON SCHEMA crm TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON crm.customers TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON crm.contacts TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON crm.customer_number_counters TO nexusdesk_app;
ALTER TABLE crm.customers ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON crm.customers
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE crm.contacts ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON crm.contacts
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE crm.customer_number_counters ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON crm.customer_number_counters
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP POLICY tenant_isolation ON crm.customers;
ALTER TABLE crm.customers DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON crm.contacts;
ALTER TABLE crm.contacts DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON crm.customer_number_counters;
ALTER TABLE crm.customer_number_counters DISABLE ROW LEVEL SECURITY;
REVOKE ALL ON crm.customers FROM nexusdesk_app;
REVOKE ALL ON crm.contacts FROM nexusdesk_app;
REVOKE ALL ON crm.customer_number_counters FROM nexusdesk_app;
REVOKE USAGE ON SCHEMA crm FROM nexusdesk_app;");
        }
    }
}
