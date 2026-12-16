using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class SessionTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Sessions = "/api/auth/sessions";

    [Fact]
    public async Task List_ShowsOnlyOwnActiveSessionsWithCurrentFirst()
    {
        using var first = await SignInAsync(Stijn);
        using var second = await SignInAsync(Stijn);
        using var unrelated = await SignInAsync(Boran);

        using var response = await first.GetAsync(Sessions);
        var sessions = (await ApiClient.JsonAsync(response)).EnumerateArray().ToList();

        Assert.Equal(2, sessions.Count);
        Assert.True(sessions[0].GetProperty("isCurrent").GetBoolean());
        Assert.False(sessions[1].GetProperty("isCurrent").GetBoolean());
        Assert.False(sessions[0].TryGetProperty("ipAddress", out _));
    }

    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36", "Desktop", "Windows", null)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36", "Desktop", "macOS", null)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1", "Mobile", "iOS", "iPhone")]
    [InlineData("Mozilla/5.0 (iPad; CPU OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1", "Tablet", "iOS", "iPad")]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36", "Mobile", "Android", null)]
    [InlineData("fictional-script/1.0", "Unknown", "Unknown", null)]
    public async Task SignIn_RecordsDeviceDetails(string userAgent, string deviceType, string operatingSystem, string? model)
    {
        using var client = Api.CreateApiClient();

        using var response = await client.SendAsync(HttpMethod.Post, "/api/auth/login",
            new { email = Stijn.Email, password = Stijn.Password }, ("User-Agent", userAgent));
        var session = Assert.Single(await SessionsAsync(Stijn));

        Assert.Equal(deviceType, session.DeviceType);
        Assert.Equal(operatingSystem, session.OperatingSystem);
        Assert.Equal(model, session.DeviceModel);
        Assert.Equal(client.RemoteIp, session.IpAddress);
        Assert.Equal(TimeSpan.FromHours(8), session.ExpiresAt - session.CreatedAt);
    }

    [Fact]
    public async Task SignIn_TruncatesOversizedUserAgent()
    {
        using var client = Api.CreateApiClient();

        using var response = await client.SendAsync(HttpMethod.Post, "/api/auth/login",
            new { email = Stijn.Email, password = Stijn.Password }, ("User-Agent", new string('a', 2000)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(512, Assert.Single(await SessionsAsync(Stijn)).UserAgent.Length);
    }

    [Fact]
    public async Task RevokeOne_EndsThatSessionOnly()
    {
        using var other = await SignInAsync(Stijn);
        using var current = await SignInAsync(Stijn);
        var otherId = (await SessionsAsync(Stijn))[0].Id;

        using var revoked = await current.DeleteAsync($"{Sessions}/{otherId}");
        using var again = await current.DeleteAsync($"{Sessions}/{otherId}");
        using var otherAfter = await other.MeAsync();
        using var currentAfter = await current.MeAsync();

        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherAfter.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentAfter.StatusCode);
        Assert.Equal(otherId.ToString(), Assert.Single(await AuditAsync(AuditActions.SessionRevoked)).TargetId);
    }

    [Fact]
    public async Task RevokeCurrent_ClearsCookie()
    {
        using var client = await SignInAsync(Stijn);
        var id = Assert.Single(await SessionsAsync(Stijn)).Id;

        using var response = await client.DeleteAsync($"{Sessions}/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(client.Cookies);
    }

    [Fact]
    public async Task RevokeOthers_KeepsCurrentSession()
    {
        using var first = await SignInAsync(Stijn);
        using var second = await SignInAsync(Stijn);
        using var current = await SignInAsync(Stijn);

        using var response = await current.DeleteAsync($"{Sessions}/others");
        using var firstAfter = await first.MeAsync();
        using var secondAfter = await second.MeAsync();
        using var currentAfter = await current.MeAsync();

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, firstAfter.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, secondAfter.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentAfter.StatusCode);
        Assert.Equal("2 sessions revoked", Assert.Single(await AuditAsync(AuditActions.OtherSessionsRevoked)).Details);
    }

    [Fact]
    public async Task SessionOfAnotherUser_CannotBeRevoked()
    {
        using var victim = await SignInAsync(Boran);
        using var attacker = await SignInAsync(Stijn);
        var id = Assert.Single(await SessionsAsync(Boran)).Id;

        using var response = await attacker.DeleteAsync($"{Sessions}/{id}");
        using var victimAfter = await victim.MeAsync();

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, victimAfter.StatusCode);
    }

    [Fact]
    public async Task ExpiredCookie_IsRejected()
    {
        using var client = await SignInAsync(Stijn);
        Api.Clock.Advance(TimeSpan.FromHours(8.1));

        using var response = await client.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ExpiredDatabaseSession_IsRejected()
    {
        using var client = await SignInAsync(Stijn);
        await UpdateSessionsAsync(session => session.ExpiresAt = DateTime.UtcNow.AddSeconds(-1));

        using var response = await client.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(client.Cookies);
    }

    [Fact]
    public async Task ActiveUse_RenewsCookieAndDatabaseSession()
    {
        using var client = await SignInAsync(Stijn);
        var before = Assert.Single(await SessionsAsync(Stijn)).ExpiresAt;
        Api.Clock.Advance(TimeSpan.FromHours(5));

        using var response = await client.MeAsync();
        Api.Clock.Advance(TimeSpan.FromHours(5));
        using var later = await client.MeAsync();

        Assert.NotEmpty(ApiClient.SetCookies(response));
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
        Assert.True(Assert.Single(await SessionsAsync(Stijn)).ExpiresAt > before.AddHours(4));
    }

    [Fact]
    public async Task Activity_IsRecordedAfterInterval()
    {
        using var client = await SignInAsync(Stijn);
        var stale = DateTime.UtcNow.AddMinutes(-10);
        await UpdateSessionsAsync(session => session.LastActiveAt = stale);

        using var response = await client.MeAsync();

        Assert.True(Assert.Single(await SessionsAsync(Stijn)).LastActiveAt > stale.AddMinutes(5));
    }

    [Fact]
    public async Task SessionEndpoints_RequireAuthentication()
    {
        using var client = Api.CreateApiClient();

        using var list = await client.GetAsync(Sessions);
        using var revoke = await client.DeleteAsync($"{Sessions}/{Guid.NewGuid()}");
        using var revokeOthers = await client.DeleteAsync($"{Sessions}/others");

        Assert.All([list, revoke, revokeOthers], response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
    }

    private Task UpdateSessionsAsync(Action<Models.UserSession> change) => WithDatabaseAsync(async context =>
    {
        (await context.UserSessions.ToListAsync()).ForEach(change);
        return await context.SaveChangesAsync();
    });
}
