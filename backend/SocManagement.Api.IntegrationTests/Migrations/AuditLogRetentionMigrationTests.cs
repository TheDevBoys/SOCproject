using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SocManagement.Api.Data;
using SocManagement.Api.IntegrationTests.Fixtures;

namespace SocManagement.Api.IntegrationTests.Migrations;

[Collection(ApiCollection.Name)]
public sealed class AuditLogRetentionMigrationTests(SqlServerFixture database) : IAsyncLifetime
{
    private const string Before = "20261221220655_EscalationReason";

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
    public async Task Up_ChangesOnlyTheAuditLogPolicy_AndDownRestoresIt()
    {
        await using var context = CreateContext();
        var before = await PoliciesAsync(context);
        Assert.Contains("Audit log|[to be decided]|Archive", before);

        await context.Database.MigrateAsync();

        Assert.Equal(before.Select(p => p == "Audit log|[to be decided]|Archive" ? "Audit log|Unlimited|Keep" : p), await PoliciesAsync(context));

        await context.GetService<IMigrator>().MigrateAsync(Before);

        Assert.Equal(before, await PoliciesAsync(context));
    }

    private static Task<List<string>> PoliciesAsync(SocDbContext context) => context.Database.SqlQuery<string>(
        $"SELECT CONCAT([DataType], '|', [RetentionNote], '|', [WhenExpired]) AS [Value] FROM [RetentionPolicies] ORDER BY [Id]").ToListAsync();

    private SocDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SocDbContext>().UseSqlServer(_connectionString).Options);
}
