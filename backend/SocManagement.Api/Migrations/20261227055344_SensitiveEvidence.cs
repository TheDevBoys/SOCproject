using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class SensitiveEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSensitive",
                table: "EvidenceFiles",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Key", "Description", "IsAssignable", "Name" },
                values: new object[] { "evidence.download-sensitive", "Download evidence files that are marked as sensitive. Also requires Download evidence.", true, "Download sensitive evidence" });

            migrationBuilder.Sql("""
                INSERT INTO [RolePermissions] ([PermissionsKey], [RoleId])
                SELECT N'evidence.download-sensitive', r.[Id]
                FROM [Roles] AS r
                WHERE r.[Key] IN (N'Tier2', N'Tier3');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Key",
                keyValue: "evidence.download-sensitive");

            migrationBuilder.DropColumn(
                name: "IsSensitive",
                table: "EvidenceFiles");
        }
    }
}
