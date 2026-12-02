using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class SmallPriorities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EscalatedByUserId",
                table: "Tickets",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tier",
                table: "Tickets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "AssignedUserId",
                table: "Alerts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Score",
                table: "Alerts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SourceDetail",
                table: "Alerts",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Key", "Description", "IsAssignable", "Name" },
                values: new object[,]
                {
                    { "alert.create", "Submit new alerts, for example from security tooling.", true, "Create alerts" },
                    { "alert.read", "View the alert queue and individual alert details.", true, "View alerts" },
                    { "alert.triage", "Assign alerts, promote them to a case, link them to an existing case or close them as false positive.", true, "Triage alerts" },
                    { "ticket.assign", "Assign a ticket to an analyst or remove the assignment.", true, "Assign tickets" },
                    { "ticket.update", "Change the status of a ticket and escalate it to the next tier.", true, "Update tickets" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_EscalatedByUserId",
                table: "Tickets",
                column: "EscalatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Alerts_AssignedUserId",
                table: "Alerts",
                column: "AssignedUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Alerts_Users_AssignedUserId",
                table: "Alerts",
                column: "AssignedUserId",
                principalTable: "Users",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Tickets_Users_EscalatedByUserId",
                table: "Tickets",
                column: "EscalatedByUserId",
                principalTable: "Users",
                principalColumn: "Id");

            // Oude ticketstatussen omzetten naar de statussen die de frontend gebruikt.
            // Open en InProgress bestaan niet meer: die tickets worden "Investigating".
            migrationBuilder.Sql("UPDATE [Tickets] SET [Status] = N'Investigating' WHERE [Status] IN (N'Open', N'InProgress');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Alerts_Users_AssignedUserId",
                table: "Alerts");

            migrationBuilder.DropForeignKey(
                name: "FK_Tickets_Users_EscalatedByUserId",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_EscalatedByUserId",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Alerts_AssignedUserId",
                table: "Alerts");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "alert.create");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "alert.read");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "alert.triage");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "ticket.assign");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "ticket.update");

            migrationBuilder.DropColumn(
                name: "EscalatedByUserId",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "Tier",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "Score",
                table: "Alerts");

            migrationBuilder.DropColumn(
                name: "SourceDetail",
                table: "Alerts");
        }
    }
}
