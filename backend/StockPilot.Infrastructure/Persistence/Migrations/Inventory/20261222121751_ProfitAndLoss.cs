using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class ProfitAndLoss : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                schema: "inventory",
                table: "SaleLine",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitCost",
                schema: "inventory",
                table: "Products",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            // Only initialize future pricing where all recorded deliveries agree.
            // Historical sales must be costed explicitly.
            migrationBuilder.Sql("""
                UPDATE inventory."Products" p
                SET "UnitCost" = c.cost
                FROM (
                    SELECT "ProductId", MIN("UnitCost") AS cost
                    FROM inventory."PurchaseOrderLines"
                    WHERE "ReceivedQuantity" > 0
                    GROUP BY "ProductId"
                    HAVING MIN("UnitCost") = MAX("UnitCost")
                ) c
                WHERE p."Id" = c."ProductId";
                """);

            migrationBuilder.CreateTable(
                name: "OperatingExpenses",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Description = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ActorEmail = table.Column<string>(type: "text", nullable: false),
                    Voided = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperatingExpenses", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperatingExpenses_Date",
                schema: "inventory",
                table: "OperatingExpenses",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OperatingExpenses",
                schema: "inventory");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                schema: "inventory",
                table: "SaleLine");

            migrationBuilder.DropColumn(
                name: "UnitCost",
                schema: "inventory",
                table: "Products");
        }
    }
}
