using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Crm.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "language",
                schema: "crm",
                table: "customers",
                type: "char(2)",
                nullable: false,
                defaultValue: "de");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customers_language",
                schema: "crm",
                table: "customers",
                sql: "language IN ('de', 'en')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_customers_language",
                schema: "crm",
                table: "customers");

            migrationBuilder.DropColumn(
                name: "language",
                schema: "crm",
                table: "customers");
        }
    }
}
