using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "company_bank_name",
                schema: "identity",
                table: "tenants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_bic",
                schema: "identity",
                table: "tenants",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_city",
                schema: "identity",
                table: "tenants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_country",
                schema: "identity",
                table: "tenants",
                type: "char(2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_email",
                schema: "identity",
                table: "tenants",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_iban",
                schema: "identity",
                table: "tenants",
                type: "character varying(34)",
                maxLength: 34,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_phone",
                schema: "identity",
                table: "tenants",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_postal_code",
                schema: "identity",
                table: "tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_street",
                schema: "identity",
                table: "tenants",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_tax_number",
                schema: "identity",
                table: "tenants",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_vat_id",
                schema: "identity",
                table: "tenants",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "identity",
                table: "tenants",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "company_bank_name",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_bic",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_city",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_country",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_email",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_iban",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_phone",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_postal_code",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_street",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_tax_number",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "company_vat_id",
                schema: "identity",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "identity",
                table: "tenants");
        }
    }
}
