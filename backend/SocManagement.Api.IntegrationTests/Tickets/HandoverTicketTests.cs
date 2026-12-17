using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.IntegrationTests.TestData;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

// Een case overdragen aan een collega met een toelichting en aandachtspunten (#80).
// Boran (Tier2, volledige toegang tot Alpha) is de eigenaar en draagt over aan Yannick (Tier1).
public sealed class HandoverTicketTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Alpha = "Test Bank Alpha";
    private const string Beta = "Test Care Beta";

    [Fact]
    public async Task Handover_MakesRecipientOwnerAndLogsWhoToWhomAndWhen()
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);
        var before = DateTime.UtcNow;

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick),
            "  Analyse half af, logs van de VPN nog bekijken  ", "  Contactpersoon reageert traag  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var dto = await ApiClient.JsonAsync(response);
        Assert.Equal(Yannick.Name, dto.GetProperty("assignedUserName").GetString());

        // Wie, aan wie en wanneer, met de teksten zonder spaties eromheen.
        var handover = Assert.Single(await WithDatabaseAsync(context => context.TicketHandovers.AsNoTracking().ToListAsync()));
        Assert.Equal((ticket, await IdAsync(Boran), await IdAsync(Yannick)), (handover.TicketId, handover.FromUserId, handover.ToUserId));
        Assert.Equal("Analyse half af, logs van de VPN nog bekijken", handover.Explanation);
        Assert.Equal("Contactpersoon reageert traag", handover.AttentionPoints);
        Assert.InRange(handover.HandedOverAt, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));

        var entry = Assert.Single(await HistoryAsync(ticket));
        Assert.Equal($"Handed over to {Yannick.Name}", entry.Action);
        Assert.Equal((await IdAsync(Boran), handover.Id), (entry.UserId, entry.HandoverId));

        var audit = Assert.Single(await AuditAsync(AuditActions.CaseHandedOver));
        Assert.Equal($"From {Boran.Name} to {Yannick.Name}: Analyse half af, logs van de VPN nog bekijken", audit.Details);

        // De ontvanger ziet de case bij zijn eigen cases, en de notities in de tijdlijn.
        // Yannick heeft MFA nog niet ingesteld; voor deze test zetten we het uit.
        await UpdateUserAsync(Yannick, user => user.MfaEnabled = false);
        using var yannick = await SignInAsync(Yannick with { MfaEnabled = false });
        using var mine = await yannick.GetAsync("/api/tickets?assignedToMe=true");
        Assert.Equal([ticket], (await ApiClient.JsonAsync(mine)).EnumerateArray().Select(t => t.GetProperty("id").GetInt32()));

        var shown = Assert.Single(await TimelineAsync(yannick, ticket));
        Assert.Equal($"Handed over to {Yannick.Name}", shown.GetProperty("action").GetString());
        Assert.Equal(Boran.Name, shown.GetProperty("userName").GetString());
        var notes = shown.GetProperty("handover");
        Assert.Equal(Yannick.Name, notes.GetProperty("toUserName").GetString());
        Assert.Equal("Analyse half af, logs van de VPN nog bekijken", notes.GetProperty("explanation").GetString());
        Assert.Equal("Contactpersoon reageert traag", notes.GetProperty("attentionPoints").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task HandoverWithoutExplanation_IsRejected(string? explanation)
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick), explanation);

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.BadRequest);
        Assert.Contains("Enter an explanation for the handover.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HandoverWithoutRecipient_IsRejected()
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        using var response = await boran.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/handover",
            new { explanation = "Ik ben morgen vrij" });

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.BadRequest);
        Assert.Contains("Choose who takes over the case.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AttentionPoints_AreOptional()
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick), "Ik ben morgen vrij", "   ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(Assert.Single(await WithDatabaseAsync(context => context.TicketHandovers.ToListAsync())).AttentionPoints);
    }

    [Theory]
    [InlineData(1000, 1000, HttpStatusCode.OK)]
    [InlineData(1001, 10, HttpStatusCode.BadRequest)]
    [InlineData(10, 1001, HttpStatusCode.BadRequest)]
    public async Task Texts_MayContainAtMost1000Characters(int explanation, int attentionPoints, HttpStatusCode expected)
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick),
            new string('x', explanation), new string('y', attentionPoints));

        Assert.Equal(expected, response.StatusCode);
    }

    // Overdragen doe je met je eigen case; een superuser die geen eigenaar is gebruikt "Assign to".
    [Fact]
    public async Task OnlyTheOwner_CanHandOver()
    {
        var ticket = await AddOwnedTicketAsync();
        using var erim = await SignInAsync(Erim);

        using var response = await HandoverAsync(erim, ticket, await IdAsync(Yannick), "Overname");

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task HandoverToYourself_IsRejected()
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Boran), "Naar mezelf");

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.BadRequest);
    }

    // Dezelfde regels als bij toewijzen. Stijn: alleen leestoegang tot Alpha en geen ticket.update.
    // Mesto: klantgebruiker van een andere klant.
    [Fact]
    public async Task Handover_ToSomeoneWhoCannotHandleTheCase_IsRejected()
    {
        var ticket = await AddOwnedTicketAsync();
        using var boran = await SignInAsync(Boran);

        foreach (var account in new[] { Stijn, Mesto })
        {
            using var response = await HandoverAsync(boran, ticket, await IdAsync(account), "Overdracht");
            Assert.Equal((account.Key, HttpStatusCode.BadRequest), (account.Key, response.StatusCode));
        }

        Assert.Equal(await IdAsync(Boran), await OwnerAsync(ticket));
        Assert.Empty(await HistoryAsync(ticket));
    }

    [Theory]
    [InlineData(TicketStatuses.Resolved)]
    [InlineData(TicketStatuses.Closed)]
    public async Task FinishedCase_CannotBeHandedOver(string status)
    {
        var ticket = await AddOwnedTicketAsync(status);
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick), "Overdracht");

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task WithoutAssignPermission_HandoverIsForbidden()
    {
        var ticket = await AddOwnedTicketAsync(grantAssign: false);
        using var boran = await SignInAsync(Boran);

        using var response = await HandoverAsync(boran, ticket, await IdAsync(Yannick), "Overdracht");

        await AssertNothingChangedAsync(response, ticket, HttpStatusCode.Forbidden);
    }

    // De klant ziet dat de case is overgedragen, maar niet de interne toelichting en aandachtspunten.
    [Fact]
    public async Task Customer_SeesHandoverLineButNotTheNotes()
    {
        var ticket = await AddTicketAsync(Beta, TicketStatuses.Open, owner: null);
        await WithDatabaseAsync(async context =>
        {
            var erim = await context.Users.SingleAsync(u => u.Email == Erim.Email);
            var nazih = await context.Users.SingleAsync(u => u.Email == Nazih.Email);
            context.TicketHistories.Add(new TicketHistory
            {
                TicketId = ticket, User = erim, Action = $"Handed over to {Nazih.Name}", Timestamp = DateTime.UtcNow,
                Handover = new TicketHandover
                {
                    TicketId = ticket, FromUser = erim, ToUser = nazih, HandedOverAt = DateTime.UtcNow,
                    Explanation = "Intern: klant is lastig", AttentionPoints = "Intern: host X nog controleren"
                }
            });
            return await context.SaveChangesAsync();
        });
        using var mesto = await SignInAsync(Mesto);

        var shown = Assert.Single(await TimelineAsync(mesto, ticket));

        Assert.Equal($"Handed over to {Nazih.Name}", shown.GetProperty("action").GetString());
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("handover").ValueKind);
        Assert.DoesNotContain("Intern", shown.GetRawText());
    }

    private async Task AssertNothingChangedAsync(HttpResponseMessage response, int ticket, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(await IdAsync(Boran), await OwnerAsync(ticket));
        Assert.Empty(await HistoryAsync(ticket));
        Assert.Empty(await WithDatabaseAsync(context => context.TicketHandovers.ToListAsync()));
        Assert.Empty(await AuditAsync(AuditActions.CaseHandedOver));
    }

    private static Task<HttpResponseMessage> HandoverAsync(ApiClient client, int ticket, Guid toUserId,
        string? explanation, string? attentionPoints = null) =>
        client.SendAsync(HttpMethod.Patch, $"/api/tickets/{ticket}/handover", new { toUserId, explanation, attentionPoints });

    private static async Task<List<JsonElement>> TimelineAsync(ApiClient client, int ticket)
    {
        using var response = await client.GetAsync($"/api/tickets/{ticket}/history");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ApiClient.JsonAsync(response)).EnumerateArray().ToList();
    }

    private async Task<Guid> IdAsync(TestAccount account) => (await UserAsync(account)).Id;

    private Task<Guid?> OwnerAsync(int ticket) => WithDatabaseAsync(context =>
        context.Tickets.Where(t => t.Id == ticket).Select(t => t.AssignedUserId).SingleAsync());

    private Task<List<TicketHistory>> HistoryAsync(int ticket) =>
        WithDatabaseAsync(context => context.TicketHistories.AsNoTracking().Where(h => h.TicketId == ticket).ToListAsync());

    // Een tier 1-case van Alpha met Boran als eigenaar. Yannick krijgt wat hij nodig heeft om hem over te nemen.
    private async Task<int> AddOwnedTicketAsync(string status = TicketStatuses.Open, bool grantAssign = true)
    {
        if (grantAssign)
        {
            await GrantAsync(UserRole.Tier2, Permissions.Tickets.Assign);
        }

        await GrantAsync(UserRole.Tier1, Permissions.Tickets.Update);
        await SetAccessAsync(Yannick, Alpha, AccessLevel.FullAccess);
        return await AddTicketAsync(Alpha, status, await IdAsync(Boran));
    }

    private Task<int> AddTicketAsync(string customerName, string status, Guid? owner) => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Testticket", Description = "Testticket", Status = status, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, AssignedUserId = owner,
            Customer = await context.Customers.SingleAsync(customer => customer.Name == customerName)
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });

    private Task GrantAsync(UserRole roleKey, string permissionKey) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == roleKey.ToString());
        role.Permissions.Add(await context.Permissions.SingleAsync(p => p.Key == permissionKey));
        return await context.SaveChangesAsync();
    });

    private Task SetAccessAsync(TestAccount account, string customerName, AccessLevel level) => WithDatabaseAsync(async context =>
    {
        var user = await context.Users.Include(u => u.TenantAccesses).SingleAsync(u => u.Email == account.Email);
        user.TenantAccesses.Add(new TenantAccess
        {
            Customer = await context.Customers.SingleAsync(customer => customer.Name == customerName),
            AccessLevel = level,
            GrantedAt = DateTime.UtcNow.AddDays(-1)
        });
        return await context.SaveChangesAsync();
    });
}
