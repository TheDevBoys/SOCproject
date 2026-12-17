using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class TicketHandovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HandoverId",
                table: "TicketHistories",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TicketHandovers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Explanation = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    AttentionPoints = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    HandedOverAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FromUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TicketId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TicketHandovers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TicketHandovers_Tickets_TicketId",
                        column: x => x.TicketId,
                        principalTable: "Tickets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketHandovers_Users_FromUserId",
                        column: x => x.FromUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TicketHandovers_Users_ToUserId",
                        column: x => x.ToUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TicketHistories_HandoverId",
                table: "TicketHistories",
                column: "HandoverId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketHandovers_FromUserId",
                table: "TicketHandovers",
                column: "FromUserId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketHandovers_TicketId",
                table: "TicketHandovers",
                column: "TicketId");

            migrationBuilder.CreateIndex(
                name: "IX_TicketHandovers_ToUserId",
                table: "TicketHandovers",
                column: "ToUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_TicketHistories_TicketHandovers_HandoverId",
                table: "TicketHistories",
                column: "HandoverId",
                principalTable: "TicketHandovers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TicketHistories_TicketHandovers_HandoverId",
                table: "TicketHistories");

            migrationBuilder.DropTable(
                name: "TicketHandovers");

            migrationBuilder.DropIndex(
                name: "IX_TicketHistories_HandoverId",
                table: "TicketHistories");

            migrationBuilder.DropColumn(
                name: "HandoverId",
                table: "TicketHistories");
        }
    }
}
