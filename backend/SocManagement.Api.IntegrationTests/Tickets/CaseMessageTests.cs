using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// Chatberichten in een case. Een medewerker schrijft namens het SOC, dus voor hem gelden dezelfde regels als bij
// de andere schrijfacties (ticket.update, volledige toegang, juiste tier). Een klant mag altijd reageren op zijn eigen case.
public sealed class CaseMessageTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task AnalystWithFullAccess_CanPostInternalAndCustomerMessages()
    {
        var ticket = await AddTicketAsync(Alpha, tier: 2);
        using var analyst = await SignInAsync(Boran);

        using var internalNote = await PostAsync(analyst, ticket, isInternal: true);
        using var toCustomer = await PostAsync(analyst, ticket, isInternal: false);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (internalNote.StatusCode, toCustomer.StatusCode));
        Assert.Equal(2, await MessageCountAsync(ticket));
    }

    // Het gat uit #104: met ReadOnly-toegang kon je wel berichten (ook aan de klant) sturen.
    [Fact]
    public async Task AnalystWithReadOnlyAccess_CanReadButNotPost()
    {
        var ticket = await AddTicketAsync(Alpha, tier: 2);
        await WithDatabaseAsync(async context =>
        {
            var access = await context.TenantAccesses.SingleAsync(a => a.User.Email == Boran.Email && a.Customer.Name == Alpha);
            access.AccessLevel = AccessLevel.ReadOnly;
            return await context.SaveChangesAsync();
        });
        using var analyst = await SignInAsync(Boran);

        using var read = await analyst.GetAsync($"/api/tickets/{ticket}/messages");
        using var post = await PostAsync(analyst, ticket, isInternal: false);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        Assert.Equal(0, await MessageCountAsync(ticket));
    }

    [Fact]
    public async Task AnalystOfLowerTier_CannotPostInHigherTierCase()
    {
        var ticket = await AddTicketAsync(Alpha, tier: 3);
        using var analyst = await SignInAsync(Boran);

        using var post = await PostAsync(analyst, ticket, isInternal: true);

        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        Assert.Equal(0, await MessageCountAsync(ticket));
    }

    [Fact]
    public async Task AnalystWithoutTicketUpdate_CannotPost()
    {
        var ticket = await AddTicketAsync(Alpha, tier: 1);
        await WithDatabaseAsync(async context =>
        {
            var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == Yannick.Email);
            user.MfaEnabled = false;
            user.TenantAccesses.Add(new TenantAccess
            {
                Customer = await context.Customers.SingleAsync(c => c.Name == Alpha),
                AccessLevel = AccessLevel.FullAccess,
                GrantedAt = DateTime.UtcNow.AddDays(-1)
            });
            return await context.SaveChangesAsync();
        });
        using var tier1 = await SignInAsync(Yannick with { MfaEnabled = false });

        using var post = await PostAsync(tier1, ticket, isInternal: true);

        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
        Assert.Equal(0, await MessageCountAsync(ticket));
    }

    // De klant heeft alleen ticket.read, maar moet wel kunnen reageren. Zijn bericht is altijd zichtbaar.
    [Fact]
    public async Task Customer_CanReplyAndTheMessageIsAlwaysVisible()
    {
        var ticket = await AddTicketAsync(Beta, tier: 1);
        using var customer = await SignInAsync(Mesto);

        using var post = await PostAsync(customer, ticket, isInternal: true);

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.False(await WithDatabaseAsync(context => context.Communications.Where(m => m.TicketId == ticket).Select(m => m.IsInternal).SingleAsync()));
    }

    private static Task<HttpResponseMessage> PostAsync(ApiClient client, int ticket, bool isInternal) =>
        client.PostAsync($"/api/tickets/{ticket}/messages", new { message = "Bericht in de case", isInternal });

    private Task<int> MessageCountAsync(int ticket) =>
        WithDatabaseAsync(context => context.Communications.CountAsync(m => m.TicketId == ticket));

    private Task<int> AddTicketAsync(string customer, int tier) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Chatcase", Description = "Chatcase", Status = TicketStatuses.Open, Priority = "Low", Tier = tier,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(c => c.Name == customer)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });
}
