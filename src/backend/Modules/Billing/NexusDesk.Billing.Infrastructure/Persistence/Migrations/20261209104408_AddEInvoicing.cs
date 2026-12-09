using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Billing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEInvoicing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "buyer_reference",
                schema: "billing",
                table: "invoices",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "issuer_small_business",
                schema: "billing",
                table: "invoices",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "language",
                schema: "billing",
                table: "invoices",
                type: "char(2)",
                nullable: false,
                defaultValue: "de");

            migrationBuilder.AddColumn<string>(
                name: "recipient_email",
                schema: "billing",
                table: "invoices",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vat_treatment",
                schema: "billing",
                table: "invoices",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Standard"); // invoices from before Phase 6a all charged German VAT

            migrationBuilder.CreateTable(
                name: "invoice_documents",
                schema: "billing",
                columns: table => new
                {
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    file_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false),
                    sha256 = table.Column<string>(type: "char(64)", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invoice_documents", x => new { x.invoice_id, x.kind });
                    table.CheckConstraint("ck_invoice_documents_kind", "kind IN ('pdf', 'xrechnung')");
                    table.ForeignKey(
                        name: "fk_invoice_documents_invoices_invoice_id",
                        column: x => x.invoice_id,
                        principalSchema: "billing",
                        principalTable: "invoices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_language",
                schema: "billing",
                table: "invoices",
                sql: "language IN ('de', 'en')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_invoices_vat_treatment",
                schema: "billing",
                table: "invoices",
                sql: "vat_treatment IN ('Standard', 'SmallBusiness', 'ReverseCharge', 'IntraCommunitySupply', 'Export')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invoice_documents",
                schema: "billing");

            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_language",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropCheckConstraint(
                name: "ck_invoices_vat_treatment",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "buyer_reference",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "issuer_small_business",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "language",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "recipient_email",
                schema: "billing",
                table: "invoices");

            migrationBuilder.DropColumn(
                name: "vat_treatment",
                schema: "billing",
                table: "invoices");
        }
    }
}
