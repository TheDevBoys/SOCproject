using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Data;
using Testcontainers.MsSql;

namespace SocManagement.Api.IntegrationTests.Fixtures;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private const string DatabaseName = "SocManagementAuthTests";

    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public string ConnectionString { get; private set; } = string.Empty;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        ConnectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = DatabaseName
        }.ConnectionString;

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();

    public SocDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SocDbContext>().UseSqlServer(ConnectionString).Options);
}
