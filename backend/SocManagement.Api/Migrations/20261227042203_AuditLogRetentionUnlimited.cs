using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogRetentionUnlimited : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE RetentionPolicies
SET RetentionNote = N'Unlimited', WhenExpired = N'Keep'
WHERE DataType = N'Audit log' AND RetentionNote = N'[to be decided]' AND WhenExpired = N'Archive';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
UPDATE RetentionPolicies
SET RetentionNote = N'[to be decided]', WhenExpired = N'Archive'
WHERE DataType = N'Audit log' AND RetentionNote = N'Unlimited' AND WhenExpired = N'Keep';");
        }
    }
}
