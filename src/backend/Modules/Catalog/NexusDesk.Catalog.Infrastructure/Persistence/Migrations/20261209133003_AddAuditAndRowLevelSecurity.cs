using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Catalog.Infrastructure.Persistence.Migrations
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
            // Products are archived, never deleted.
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
GRANT USAGE ON SCHEMA catalog TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON catalog.products TO nexusdesk_app;
ALTER TABLE catalog.products ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON catalog.products
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP POLICY tenant_isolation ON catalog.products;
ALTER TABLE catalog.products DISABLE ROW LEVEL SECURITY;
REVOKE ALL ON catalog.products FROM nexusdesk_app;
REVOKE USAGE ON SCHEMA catalog FROM nexusdesk_app;");
        }
    }
}
