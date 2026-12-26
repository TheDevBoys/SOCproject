using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SocManagement.Api.Data;
using SocManagement.Api.IntegrationTests.Fixtures;

namespace SocManagement.Api.IntegrationTests.Migrations;

// Migraties bij het opstarten (#164): productie mag na een deploy niet achterlopen op de code.
// Eigen, lege database per test.
[Collection(ApiCollection.Name)]
public sealed class MigrateOnStartupTests(SqlServerFixture database) : IAsyncLifetime
{
    private readonly string _connectionString = new SqlConnectionStringBuilder(database.ConnectionString)
    {
        InitialCatalog = $"Startup{Guid.NewGuid():N}"
    }.ConnectionString;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var context = CreateContext();
        await context.Database.EnsureDeletedAsync();
    }

    // Eerste start na een deploy: alle migraties erin. Volgende start: niets meer te doen.
    [Fact]
    public async Task NewMigrations_AreAppliedOnStart_AndANextStartChangesNothing()
    {
        await using var context = CreateContext();

        await StartApiAsync(migrateOnStartup: true);
        var afterFirstStart = (await context.Database.GetAppliedMigrationsAsync()).ToList();
        await StartApiAsync(migrateOnStartup: true);

        Assert.Equal(context.Database.GetMigrations(), afterFirstStart);
        Assert.Equal(afterFirstStart, await context.Database.GetAppliedMigrationsAsync());
    }

    // Lokaal en in de tests staat het uit: daar mag een gedeelde database niet ongemerkt veranderen.
    [Fact]
    public async Task WithoutTheSetting_TheDatabaseIsNotTouched()
    {
        await CreateEmptyDatabaseAsync();

        await StartApiAsync(migrateOnStartup: false);

        await using var context = CreateContext();
        Assert.Empty(await context.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public void Production_HasTheSettingOn()
    {
        var production = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Production.json")
            .Build();
        var other = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Development.json")
            .Build();

        Assert.True(production.GetValue<bool>("Database:MigrateOnStartup"));
        Assert.False(other.GetValue<bool>("Database:MigrateOnStartup"));
    }

    private async Task StartApiAsync(bool migrateOnStartup)
    {
        await using var api = new AuthApiFactory(_connectionString).WithWebHostBuilder(builder =>
            builder.UseSetting("Database:MigrateOnStartup", migrateOnStartup.ToString()));
        // Services opvragen start de API, net als bij een deploy.
        _ = api.Services;
    }

    private async Task CreateEmptyDatabaseAsync()
    {
        var name = new SqlConnectionStringBuilder(_connectionString).InitialCatalog;
        await using var master = new SqlConnection(new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" }.ConnectionString);
        await master.OpenAsync();
        await using var command = new SqlCommand($"CREATE DATABASE [{name}]", master);
        await command.ExecuteNonQueryAsync();
    }

    private SocDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SocDbContext>().UseSqlServer(_connectionString).Options);
}
