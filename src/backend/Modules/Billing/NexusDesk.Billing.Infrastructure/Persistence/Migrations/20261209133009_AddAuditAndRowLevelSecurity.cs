using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Billing.Infrastructure.Persistence.Migrations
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
            // Only drafts (and their lines) can be deleted – enforced by the domain; payments and stored documents (GoBD) are
            // insert-only for the API.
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
GRANT USAGE ON SCHEMA billing TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON billing.invoices TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON billing.invoice_lines TO nexusdesk_app;
GRANT SELECT, INSERT ON billing.payments TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON billing.invoice_number_sequences TO nexusdesk_app;
GRANT SELECT, INSERT ON billing.invoice_documents TO nexusdesk_app;
ALTER TABLE billing.invoices ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.invoices
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE billing.invoice_lines ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.invoice_lines
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE billing.payments ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.payments
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE billing.invoice_number_sequences ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.invoice_number_sequences
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);
ALTER TABLE billing.invoice_documents ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON billing.invoice_documents
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP POLICY tenant_isolation ON billing.invoices;
ALTER TABLE billing.invoices DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON billing.invoice_lines;
ALTER TABLE billing.invoice_lines DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON billing.payments;
ALTER TABLE billing.payments DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON billing.invoice_number_sequences;
ALTER TABLE billing.invoice_number_sequences DISABLE ROW LEVEL SECURITY;
DROP POLICY tenant_isolation ON billing.invoice_documents;
ALTER TABLE billing.invoice_documents DISABLE ROW LEVEL SECURITY;
REVOKE ALL ON billing.invoices FROM nexusdesk_app;
REVOKE ALL ON billing.invoice_lines FROM nexusdesk_app;
REVOKE ALL ON billing.payments FROM nexusdesk_app;
REVOKE ALL ON billing.invoice_number_sequences FROM nexusdesk_app;
REVOKE ALL ON billing.invoice_documents FROM nexusdesk_app;
REVOKE USAGE ON SCHEMA billing FROM nexusdesk_app;");
        }
    }
}
