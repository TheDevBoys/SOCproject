using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

public sealed class GlobalSearchTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Theory]
    [InlineData("CASE-{0:D4}", true)]
    [InlineData(" case-{0} ", true)]
    [InlineData("{0:D4}", true)]
    [InlineData("ALR-{0}", false)]
    [InlineData("CASE-", false)]
    [InlineData("CASE-abc", false)]
    public async Task Search_FindsCaseByReference(string format, bool found)
    {
        var ticket = await AddTicketAsync(Alpha, "Phishing");
        await AddTicketAsync(Alpha, "Malware");
        using var client = await SignInAsync(Erim);

        int[] expected = found ? [ticket] : [];
        Assert.Equal(expected, await SearchCasesAsync(client, string.Format(format, ticket)));
    }

    [Fact]
    public async Task Search_ByReferenceOfAnotherCustomer_FindsNothing()
    {
        var beta = await AddTicketAsync(Beta, "Malware");
        using var client = await SignInAsync(Boran);

        Assert.Empty(await SearchCasesAsync(client, $"CASE-{beta:D4}"));
    }

    private static async Task<int[]> SearchCasesAsync(ApiClient client, string search)
    {
        using var response = await client.GetAsync($"/api/search?q={Uri.EscapeDataString(search)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).GetProperty("cases").EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32()).ToArray();
    }

    private Task<int> AddTicketAsync(string customer, string title) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = title, Description = title, Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(c => c.Name == customer)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });
}
