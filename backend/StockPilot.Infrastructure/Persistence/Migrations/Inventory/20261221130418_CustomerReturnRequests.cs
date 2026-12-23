using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class CustomerReturnRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReturnRequests",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SaleId = table.Column<int>(type: "integer", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RejectionReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SaleReturnId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnRequests_SaleReturns_SaleReturnId",
                        column: x => x.SaleReturnId,
                        principalSchema: "inventory",
                        principalTable: "SaleReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnRequests_Sales_SaleId",
                        column: x => x.SaleId,
                        principalSchema: "inventory",
                        principalTable: "Sales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ReturnRequestLines",
                schema: "inventory",
                columns: table => new
                {
                    ReturnRequestId = table.Column<int>(type: "integer", nullable: false),
                    SaleLineId = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Resellable = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnRequestLines", x => new { x.ReturnRequestId, x.SaleLineId });
                    table.ForeignKey(
                        name: "FK_ReturnRequestLines_ReturnRequests_ReturnRequestId",
                        column: x => x.ReturnRequestId,
                        principalSchema: "inventory",
                        principalTable: "ReturnRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ReturnRequestLines_SaleLine_SaleLineId",
                        column: x => x.SaleLineId,
                        principalSchema: "inventory",
                        principalTable: "SaleLine",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRequestLines_SaleLineId",
                schema: "inventory",
                table: "ReturnRequestLines",
                column: "SaleLineId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRequests_SaleId",
                schema: "inventory",
                table: "ReturnRequests",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRequests_SaleReturnId",
                schema: "inventory",
                table: "ReturnRequests",
                column: "SaleReturnId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnRequests_Status_CreatedUtc",
                schema: "inventory",
                table: "ReturnRequests",
                columns: new[] { "Status", "CreatedUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReturnRequestLines",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "ReturnRequests",
                schema: "inventory");
        }
    }
}
