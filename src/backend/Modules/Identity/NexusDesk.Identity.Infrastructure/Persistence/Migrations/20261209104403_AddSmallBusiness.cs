using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NexusDesk.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSmallBusiness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "company_small_business",
                schema: "identity",
                table: "tenants",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "company_small_business",
                schema: "identity",
                table: "tenants");
        }
    }
}
