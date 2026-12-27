using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocManagement.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'
                CREATE TRIGGER TR_AuditLogs_AppendOnly ON AuditLogs
                AFTER UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;

                    IF NOT EXISTS (SELECT 1 FROM deleted)
                        RETURN;

                    IF NOT EXISTS (SELECT 1 FROM inserted)
                        THROW 51000, ''Audit log entries cannot be deleted.'', 1;

                    IF UPDATE(OccurredAt) OR UPDATE(ActorName) OR UPDATE(Category) OR UPDATE(Action)
                        OR UPDATE(TargetType) OR UPDATE(TargetId) OR UPDATE(TargetName)
                        OR UPDATE(IpAddress) OR UPDATE(Success) OR UPDATE(Details)
                        OR EXISTS (
                            SELECT 1
                            FROM inserted i
                            JOIN deleted d ON d.Id = i.Id
                            WHERE (i.ActorId IS NOT NULL AND (d.ActorId IS NULL OR d.ActorId <> i.ActorId))
                               OR (i.CustomerId IS NOT NULL AND (d.CustomerId IS NULL OR d.CustomerId <> i.CustomerId))
                               OR (i.ActorId IS NULL AND EXISTS (SELECT 1 FROM Users u WHERE u.Id = d.ActorId))
                               OR (i.CustomerId IS NULL AND EXISTS (SELECT 1 FROM Customers c WHERE c.Id = d.CustomerId)))
                        THROW 51000, ''Audit log entries cannot be changed.'', 1;
                END');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER TR_AuditLogs_AppendOnly;");
        }
    }
}
