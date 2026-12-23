using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StockPilot.Infrastructure.Persistence.Migrations.Inventory
{
    /// <inheritdoc />
    public partial class AdminNotificationReads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReturnNotificationReads",
                schema: "inventory",
                columns: table => new
                {
                    AdminId = table.Column<string>(type: "character varying(450)", maxLength: 450, nullable: false),
                    RequestId = table.Column<int>(type: "integer", nullable: false),
                    ReadUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnNotificationReads", x => new { x.AdminId, x.RequestId });
                    table.ForeignKey(
                        name: "FK_ReturnNotificationReads_ReturnRequests_RequestId",
                        column: x => x.RequestId,
                        principalSchema: "inventory",
                        principalTable: "ReturnRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnNotificationReads_RequestId",
                schema: "inventory",
                table: "ReturnNotificationReads",
                column: "RequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReturnNotificationReads",
                schema: "inventory");
        }
    }
}
