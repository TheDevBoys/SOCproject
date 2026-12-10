using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddPagePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Key", "Description", "IsAssignable", "Name" },
                values: new object[,]
                {
                    { "audit.read", "View the audit log: sign-ins, changes to users, roles and customer access, and other recorded actions.", true, "View audit log" },
                    { "report.read", "View SOC reports with alert, case and SLA figures for the customers you have access to.", true, "View SOC reports" },
                    { "retention.read", "View how long alerts, cases and logs are kept per customer.", true, "View retention policy" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "audit.read");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "report.read");

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "retention.read");
        }
    }
}
