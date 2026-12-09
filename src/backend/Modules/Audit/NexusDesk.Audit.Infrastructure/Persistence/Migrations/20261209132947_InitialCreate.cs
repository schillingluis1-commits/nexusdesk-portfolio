using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace NexusDesk.Audit.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "audit");

            migrationBuilder.CreateTable(
                name: "entries",
                schema: "audit",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    entity_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity_label = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    part = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    part_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    changes = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entries", x => x.id);
                    table.CheckConstraint("ck_entries_action", "action IN ('Created', 'Updated', 'Deleted')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_entries_record",
                schema: "audit",
                table: "entries",
                columns: new[] { "tenant_id", "entity_type", "entity_id", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_entries_tenant",
                schema: "audit",
                table: "entries",
                columns: new[] { "tenant_id", "id" });

            // Phase 6b: the API logs in as the restricted role nexusdesk_app (see NexusDesk.Persistence.DatabaseRoles).
            // The role is created here when missing (without login); operations give it a login and password.
            // Rights are granted table by table, so a new table is unreachable until a migration grants it.
            // The audit log: the API may add and read entries, never change or delete them. Rows only for the request's tenant.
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
GRANT USAGE ON SCHEMA audit TO nexusdesk_app;
GRANT SELECT, INSERT ON audit.entries TO nexusdesk_app;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA audit TO nexusdesk_app;
ALTER TABLE audit.entries ENABLE ROW LEVEL SECURITY;
CREATE POLICY tenant_isolation ON audit.entries
    USING (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid)
    WITH CHECK (tenant_id = NULLIF(current_setting('app.tenant_id', true), '')::uuid);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP POLICY tenant_isolation ON audit.entries;
ALTER TABLE audit.entries DISABLE ROW LEVEL SECURITY;
REVOKE USAGE ON ALL SEQUENCES IN SCHEMA audit FROM nexusdesk_app;
REVOKE ALL ON audit.entries FROM nexusdesk_app;
REVOKE USAGE ON SCHEMA audit FROM nexusdesk_app;");

            migrationBuilder.DropTable(
                name: "entries",
                schema: "audit");
        }
    }
}
