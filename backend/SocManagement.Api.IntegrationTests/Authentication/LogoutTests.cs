using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class LogoutTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task Logout_RevokesSessionServerSideAndClearsCookies()
    {
        using var client = await SignInAsync(Stijn);
        var cookie = client.Cookies[ApiClient.SessionCookie];

        using var response = await client.PostAsync("/api/auth/logout");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(client.Cookies);

        client.Cookies[ApiClient.SessionCookie] = cookie;
        using var replay = await client.MeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.NotNull(Assert.Single(await SessionsAsync(Stijn)).RevokedAt);
    }

    [Fact]
    public async Task Logout_KeepsOtherSessions()
    {
        using var first = await SignInAsync(Stijn);
        using var second = await SignInAsync(Stijn);

        using var logout = await first.PostAsync("/api/auth/logout");
        using var response = await second.MeAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Logout_WithoutSession_SucceedsWithoutAuditEntry()
    {
        using var client = Api.CreateApiClient();

        using var response = await client.PostAsync("/api/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await AuditAsync(AuditActions.Logout));
    }

    [Fact]
    public async Task Logout_ClearsPendingMfa()
    {
        using var client = await StartMfaAsync(Boran);

        using var response = await client.PostAsync("/api/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(client.Cookies);
    }
}
