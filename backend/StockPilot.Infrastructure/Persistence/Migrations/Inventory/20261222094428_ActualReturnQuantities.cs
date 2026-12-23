using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class ActualReturnQuantities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Received",
                schema: "inventory",
                table: "ReturnRequestLines",
                type: "integer",
                nullable: true);

            // Earlier inspections always covered the entire requested quantity.
            migrationBuilder.Sql("""
                UPDATE inventory."ReturnRequestLines"
                SET "Received" = "Quantity" WHERE "Resellable" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Received",
                schema: "inventory",
                table: "ReturnRequestLines");
        }
    }
}
