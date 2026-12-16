using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.Data;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// De mock-cases moeten dezelfde tierregel volgen als echte cases, anders lijkt de regel kapot bij het testen.
// Eigen database: de mockdata mag de andere tests niet raken.
[Collection(ApiCollection.Name)]
public sealed class MockCaseTierTests(SqlServerFixture database) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        var connectionString = new SqlConnectionStringBuilder(database.ConnectionString)
        {
            InitialCatalog = $"MockCases{Guid.NewGuid():N}"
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
    public async Task MockCases_FollowTheTierRuleAndHaveASuitableOwner()
    {
        var tickets = await TicketsAsync();

        Assert.NotEmpty(tickets);
        Assert.All(tickets, ticket => Assert.True(ticket.Tier >= StartTier(ticket), $"{ticket.Title} is op tier {ticket.Tier}"));

        // Een eigenaar met een te lage rol of zonder toegang tot de klant kan zijn eigen case niet behandelen.
        foreach (var ticket in tickets.Where(ticket => ticket.AssignedUserId != null))
        {
            var lowRoles = TicketTiers.RolesBelow(ticket.Tier);
            Assert.False(await WithDatabaseAsync(context => context.Users
                .AnyAsync(user => user.Id == ticket.AssignedUserId && lowRoles.Contains(user.AccessRole.Key))), ticket.Title);
        }

        // Elke wachtrij boven tier 1 heeft iets om op te pakken na een escalatie.
        Assert.Equal([2, 3], tickets.Where(ticket => ticket.EscalatedByUserId != null).Select(ticket => ticket.Tier).Order());
    }

    private static int StartTier(Ticket ticket) => TicketTiers.ForPriority(Enum.Parse<TicketPriority>(ticket.Priority));

    private Task<List<Ticket>> TicketsAsync() => WithDatabaseAsync(context => context.Tickets.AsNoTracking().ToListAsync());

    private async Task<T> WithDatabaseAsync<T>(Func<SocDbContext, Task<T>> action)
    {
        using var scope = _services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<SocDbContext>());
    }
}
