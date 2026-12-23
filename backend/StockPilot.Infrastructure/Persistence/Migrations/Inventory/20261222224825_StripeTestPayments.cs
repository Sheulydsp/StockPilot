using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class StripeTestPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PaidUtc",
                schema: "inventory",
                table: "CustomerOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentIntent",
                schema: "inventory",
                table: "CustomerOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                schema: "inventory",
                table: "CustomerOrders",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SessionId",
                schema: "inventory",
                table: "CustomerOrders",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TestRefunds",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    ProviderId = table.Column<string>(type: "text", nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NextAttemptUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TestRefunds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TestRefunds_CustomerOrders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "inventory",
                        principalTable: "CustomerOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOrders_PaymentIntent",
                schema: "inventory",
                table: "CustomerOrders",
                column: "PaymentIntent",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOrders_PaymentStatus_CreatedUtc",
                schema: "inventory",
                table: "CustomerOrders",
                columns: new[] { "PaymentStatus", "CreatedUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerOrders_SessionId",
                schema: "inventory",
                table: "CustomerOrders",
                column: "SessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestRefunds_OrderId",
                schema: "inventory",
                table: "TestRefunds",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_TestRefunds_ProviderId",
                schema: "inventory",
                table: "TestRefunds",
                column: "ProviderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TestRefunds_State_NextAttemptUtc",
                schema: "inventory",
                table: "TestRefunds",
                columns: new[] { "State", "NextAttemptUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TestRefunds",
                schema: "inventory");

            migrationBuilder.DropIndex(
                name: "IX_CustomerOrders_PaymentIntent",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropIndex(
                name: "IX_CustomerOrders_PaymentStatus_CreatedUtc",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropIndex(
                name: "IX_CustomerOrders_SessionId",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropColumn(
                name: "PaidUtc",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropColumn(
                name: "PaymentIntent",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                schema: "inventory",
                table: "CustomerOrders");

            migrationBuilder.DropColumn(
                name: "SessionId",
                schema: "inventory",
                table: "CustomerOrders");
        }
    }
}
