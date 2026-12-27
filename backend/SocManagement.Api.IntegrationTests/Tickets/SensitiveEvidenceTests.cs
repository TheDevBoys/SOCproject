using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Models;

namespace SocManagement.Api.IntegrationTests.Tickets;

public sealed class SensitiveEvidenceTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Theory]
    [InlineData(false, new[] { Permissions.Evidence.Download }, HttpStatusCode.OK)]
    [InlineData(true, new[] { Permissions.Evidence.Download }, HttpStatusCode.Forbidden)]
    [InlineData(true, new[] { Permissions.Evidence.DownloadSensitive }, HttpStatusCode.Forbidden)]
    [InlineData(true, new[] { Permissions.Evidence.Download, Permissions.Evidence.DownloadSensitive }, HttpStatusCode.OK)]
    public async Task Download_OfASensitiveFile_NeedsBothPermissions(bool sensitive, string[] permissions, HttpStatusCode expected)
    {
        var ticket = await AddTicketAsync();
        await GrantToTier2Async(permissions);
        using var analyst = await SignInAsync(Boran);
        var file = await UploadAsync(analyst, ticket, sensitive);

        using var response = await analyst.GetAsync($"/api/tickets/{ticket}/evidence/{file.GetProperty("id").GetInt32()}/download");

        Assert.Equal(sensitive, file.GetProperty("isSensitive").GetBoolean());
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.OK ? 1 : 0, (await AuditAsync(AuditActions.EvidenceDownloaded)).Count);
    }

    [Fact]
    public async Task RefusedDownload_IsAuditedWithoutContent()
    {
        var ticket = await AddTicketAsync();
        await GrantToTier2Async(Permissions.Evidence.Download);
        using var analyst = await SignInAsync(Boran);
        var file = await UploadAsync(analyst, ticket, sensitive: true);

        using var response = await analyst.GetAsync($"/api/tickets/{ticket}/evidence/{file.GetProperty("id").GetInt32()}/download");

        var entry = Assert.Single(await AuditAsync(AuditActions.EvidenceDownloadDenied));
        Assert.False(entry.Success);
        Assert.EndsWith("bewijs.txt", entry.TargetName);
        Assert.DoesNotContain("geheim", await response.Content.ReadAsStringAsync());
    }

    private static async Task<JsonElement> UploadAsync(ApiClient client, int ticket, bool sensitive)
    {
        using var response = await client.PostAsync($"/api/tickets/{ticket}/evidence", new MultipartFormDataContent
        {
            { new ByteArrayContent("geheim"u8.ToArray()), "file", "bewijs.txt" },
            { new StringContent("30"), "retentionDays" },
            { new StringContent(sensitive.ToString()), "isSensitive" }
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ApiClient.JsonAsync(response);
    }

    private Task GrantToTier2Async(params string[] keys) => WithDatabaseAsync(async context =>
    {
        var role = await context.Roles.Include(r => r.Permissions).SingleAsync(r => r.Key == nameof(UserRole.Tier2));
        foreach (var permission in await context.Permissions.Where(p => keys.Contains(p.Key)).ToListAsync())
        {
            role.Permissions.Add(permission);
        }

        return await context.SaveChangesAsync();
    });

    private Task<int> AddTicketAsync() => WithDatabaseAsync(async context =>
    {
        var ticket = new Ticket
        {
            Title = "Phishing", Description = "Phishing", Status = TicketStatuses.New, Priority = "Low", Tier = 1,
            CreatedAt = DateTime.UtcNow, Customer = await context.Customers.SingleAsync(c => c.Name == "Test Bank Alpha")
        };
        context.Tickets.Add(ticket);
        await context.SaveChangesAsync();
        return ticket.Id;
    });
}
