using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class ProcessRolePermissions : Migration
    {
        private const string Defaults = """
            (VALUES
                ('TicketIntakeOfficer', 'alert.read'), ('TicketIntakeOfficer', 'ticket.read'), ('TicketIntakeOfficer', 'ticket.create'),
                ('Engineer', 'ticket.read'),
                ('ForensicAnalyst', 'alert.read'), ('ForensicAnalyst', 'ticket.read'),
                ('ForensicAnalyst', 'evidence.download'), ('ForensicAnalyst', 'evidence.download-sensitive')
            ) AS d (RoleKey, PermissionKey)
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                INSERT INTO [RolePermissions] ([PermissionsKey], [RoleId])
                SELECT p.[Key], r.[Id]
                FROM {Defaults}
                JOIN [Roles] AS r ON r.[Key] = d.RoleKey
                JOIN [Permissions] AS p ON p.[Key] = d.PermissionKey
                WHERE NOT EXISTS (
                    SELECT 1 FROM [RolePermissions] AS x
                    WHERE x.[RoleId] = r.[Id] AND x.[PermissionsKey] = p.[Key]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                DELETE x
                FROM [RolePermissions] AS x
                JOIN [Roles] AS r ON r.[Id] = x.[RoleId]
                JOIN {Defaults} ON d.RoleKey = r.[Key] AND d.PermissionKey = x.[PermissionsKey];
                """);
        }
    }
}
