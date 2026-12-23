using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class HistoryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ReturnRequests_CreatedUtc_Id",
                schema: "inventory",
                table: "ReturnRequests",
                columns: new[] { "CreatedUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOrders_CreatedUtc_Id",
                schema: "inventory",
                table: "CustomerOrders",
                columns: new[] { "CreatedUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOrders_CustomerId_CreatedUtc_Id",
                schema: "inventory",
                table: "CustomerOrders",
                columns: new[] { "CustomerId", "CreatedUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReturnRequests_CreatedUtc_Id",
                schema: "inventory",
                table: "ReturnRequests");

            migrationBuilder.DropIndex(
                name: "IX_CustomerOrders_CreatedUtc_Id",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropIndex(
                name: "IX_CustomerOrders_CustomerId_CreatedUtc_Id",
                schema: "inventory",
                table: "CustomerOrders");
        }
    }
}
