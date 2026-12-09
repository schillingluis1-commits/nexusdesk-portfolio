using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Identity.Infrastructure.Persistence.Migrations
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
            // Identity tables get no row-level security: login looks up a user's memberships before a tenant is chosen, and
            // registration creates the tenant. Their tenant isolation stays with the EF Core query filters.
            migrationBuilder.Sql(@"DO $$
BEGIN
    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'nexusdesk_app') THEN
        CREATE ROLE nexusdesk_app NOLOGIN;
    END IF;
END
$$;
GRANT USAGE ON SCHEMA identity TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON identity.users TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON identity.user_claims TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON identity.user_logins TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON identity.user_tokens TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE ON identity.tenants TO nexusdesk_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON identity.memberships TO nexusdesk_app;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA identity TO nexusdesk_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"REVOKE USAGE ON ALL SEQUENCES IN SCHEMA identity FROM nexusdesk_app;
REVOKE ALL ON identity.users FROM nexusdesk_app;
REVOKE ALL ON identity.user_claims FROM nexusdesk_app;
REVOKE ALL ON identity.user_logins FROM nexusdesk_app;
REVOKE ALL ON identity.user_tokens FROM nexusdesk_app;
REVOKE ALL ON identity.tenants FROM nexusdesk_app;
REVOKE ALL ON identity.memberships FROM nexusdesk_app;
REVOKE USAGE ON SCHEMA identity FROM nexusdesk_app;");
        }
    }
}
