using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SocManagement.Api.Data;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Migrations;

// De migratie EscalationReason (#162) haalt de reden uit bestaande escalatieregels.
// Eigen database, want hij gaat terug naar een oudere migratie.
[Collection(ApiCollection.Name)]
public sealed class EscalationReasonMigrationTests(SqlServerFixture database) : IAsyncLifetime
{
    private const string Before = "20261220192435_IncidentReports";

    private readonly string _connectionString = new SqlConnectionStringBuilder(database.ConnectionString)
    {
        InitialCatalog = $"Migration{Guid.NewGuid():N}"
    }.ConnectionString;

    public async Task InitializeAsync()
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(Before);
    }

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Up_MovesTheReasonOutOfOldEscalations_AndDownPutsItBack()
    {
        var ticket = await AddTicketAsync();
        await InsertOldRowAsync(ticket, "Escalated from tier 1 to tier 2: Mogelijk ransomware: tier 2 nodig");
        await InsertOldRowAsync(ticket, "Escalated from tier 2 to tier 3: Data verlaat het netwerk");
        await InsertOldRowAsync(ticket, "Status changed from Open to Waiting on customer: Wacht op logs");
        await InsertOldRowAsync(ticket, "Escalated from tier 1 to tier 2");

        await using (var context = CreateContext())
        {
            await context.Database.MigrateAsync();
            var rows = await context.TicketHistories.OrderBy(h => h.Id).Select(h => new { h.Action, h.Reason }).ToListAsync();

            Assert.Equal(
            [
                new { Action = "Escalated from tier 1 to tier 2", Reason = (string?)"Mogelijk ransomware: tier 2 nodig" },
                new { Action = "Escalated from tier 2 to tier 3", Reason = (string?)"Data verlaat het netwerk" },
                new { Action = "Status changed from Open to Waiting on customer: Wacht op logs", Reason = (string?)null },
                new { Action = "Escalated from tier 1 to tier 2", Reason = (string?)null },
            ], rows);

            await context.GetService<IMigrator>().MigrateAsync(Before);
        }

        Assert.Equal(
        [
            "Escalated from tier 1 to tier 2: Mogelijk ransomware: tier 2 nodig",
            "Escalated from tier 2 to tier 3: Data verlaat het netwerk",
            "Status changed from Open to Waiting on customer: Wacht op logs",
            "Escalated from tier 1 to tier 2",
        ], await OldActionsAsync());
    }

    private SocDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SocDbContext>().UseSqlServer(_connectionString).Options);

    // Op de oude migratie bestaat de kolom Reason nog niet, dus schrijven en lezen we met SQL.
    private async Task<int> AddTicketAsync()
    {
        await using var context = CreateContext();
        var userId = Guid.NewGuid();
        var ids = await context.Database.SqlQuery<int>($"""
            INSERT INTO [Customers] ([Name], [Sector], [DataIsolation], [RetentionDays], [DataResidency], [ContactName], [ContactEmail], [Status])
            VALUES (N'Migratieklant', N'', 0, 90, N'', N'', N'', 0);
            DECLARE @customer int = SCOPE_IDENTITY();
            INSERT INTO [Users] ([Id], [Name], [Email], [PasswordHash], [RoleId], [MfaEnabled], [MfaConfirmed], [SecurityStamp], [FailedLoginAttempts], [Status], [CustomerAccess])
            SELECT {userId}, N'Migratie', N'migratie@devboyzTest.com', N'', MIN([Id]), 0, 0, N'x', 0, 0, N'' FROM [Roles];
            INSERT INTO [Tickets] ([Title], [Description], [Status], [Severity], [Priority], [Tier], [CreatedAt], [CustomerId])
            OUTPUT INSERTED.[Id] AS [Value]
            VALUES (N'Migratieticket', N'', N'Open', 0, N'Low', 1, SYSUTCDATETIME(), @customer);
            """).ToListAsync();
        return ids.Single();
    }

    private async Task InsertOldRowAsync(int ticket, string action)
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO [TicketHistories] ([Action], [Timestamp], [TicketId], [UserId])
            SELECT {action}, SYSUTCDATETIME(), {ticket}, [Id] FROM [Users] WHERE [Email] = N'migratie@devboyzTest.com';
            """);
    }

    private async Task<List<string>> OldActionsAsync()
    {
        await using var context = CreateContext();
        return await context.Database.SqlQuery<string>($"SELECT [Action] AS [Value] FROM [TicketHistories] ORDER BY [Id]").ToListAsync();
    }
}
