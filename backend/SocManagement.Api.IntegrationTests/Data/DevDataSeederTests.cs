using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Data;

// De seed-data (#112): iedereen test met dezelfde klanten en gebruikers.
// Eigen database: de mockdata mag de andere tests niet raken.
[Collection(ApiCollection.Name)]
public sealed class DevDataSeederTests(SqlServerFixture database) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        var connectionString = new SqlConnectionStringBuilder(database.ConnectionString)
        {
            InitialCatalog = $"Seed{Guid.NewGuid():N}"
        }.ConnectionString;

        _services = new ServiceCollection()
            .AddLogging()
            .AddDbContext<SocDbContext>(options => options.UseSqlServer(connectionString))
            .AddScoped<IPasswordHasher<User>, PasswordHasher<User>>()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["DevSeed:Password"] = "Fictional-Password-1!" })
                .Build())
            .BuildServiceProvider();

        await WithDatabaseAsync(async context => { await context.Database.MigrateAsync(); return true; });
        await DevDataSeeder.SeedAsync(_services);
    }

    public async Task DisposeAsync()
    {
        await WithDatabaseAsync(context => context.Database.EnsureDeletedAsync());
        await _services.DisposeAsync();
    }

    [Fact]
    public async Task EmptyDatabase_GetsAtLeastThreeCustomers()
    {
        Assert.True(await WithDatabaseAsync(context => context.Customers.CountAsync()) >= 3);
    }

    // Ook de rollen uit het ticketproces (tiers en intake) hebben een actieve gebruiker om mee in te loggen.
    [Fact]
    public async Task EveryRole_HasAnActiveTestUser()
    {
        var rolesWithUser = await WithDatabaseAsync(context => context.Users
            .Where(user => user.Status == UserStatus.Active && user.PasswordHash != "")
            .Select(user => user.AccessRole.Key)
            .Distinct()
            .ToListAsync());

        Assert.Empty(Enum.GetNames<UserRole>().Except(rolesWithUser));
    }

    [Fact]
    public async Task SeedingAgain_AddsNoDuplicates()
    {
        var before = await CountsAsync();

        await DevDataSeeder.SeedAsync(_services);

        Assert.Equal(before, await CountsAsync());
        Assert.False(await WithDatabaseAsync(context => context.Users.GroupBy(user => user.Email).AnyAsync(group => group.Count() > 1)));
        Assert.False(await WithDatabaseAsync(context => context.Customers.GroupBy(customer => customer.Name).AnyAsync(group => group.Count() > 1)));
    }

    private Task<(int Customers, int Users, int Tickets, int Alerts)> CountsAsync() => WithDatabaseAsync(async context =>
        (await context.Customers.CountAsync(), await context.Users.CountAsync(),
         await context.Tickets.CountAsync(), await context.Alerts.CountAsync()));

    private async Task<T> WithDatabaseAsync<T>(Func<SocDbContext, Task<T>> action)
    {
        using var scope = _services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<SocDbContext>());
    }
}
