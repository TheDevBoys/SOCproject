using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;

namespace SocManagement.Api.IntegrationTests.Helpers;

public static class DatabaseCleaner
{
    public static Task CleanAsync(SocDbContext context) => context.Database.ExecuteSqlRawAsync("""
        TRUNCATE TABLE AuditLogs;
        DECLARE @tables TABLE (Name nvarchar(300));
        INSERT INTO @tables
        SELECT QUOTENAME(SCHEMA_NAME(schema_id)) + N'.' + QUOTENAME(name)
        FROM sys.tables
        WHERE name NOT IN (N'__EFMigrationsHistory', N'DataProtectionKeys', N'Permissions', N'Roles', N'RetentionPolicies');
        DECLARE @sql nvarchar(max) = N'';
        SELECT @sql += N'ALTER TABLE ' + Name + N' NOCHECK CONSTRAINT ALL;' FROM @tables;
        SELECT @sql += N'DELETE FROM ' + Name + N';' FROM @tables;
        SELECT @sql += N'ALTER TABLE ' + Name + N' WITH CHECK CHECK CONSTRAINT ALL;' FROM @tables;
        EXEC sp_executesql @sql;
        """);
}
