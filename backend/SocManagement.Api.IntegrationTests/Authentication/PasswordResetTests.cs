using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class PasswordResetTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string NewPassword = "Nieuw-Fictief-Wachtwoord-1";

    [Fact]
    public async Task Reset_ChangesPasswordEndsSessionsAndStillRequiresMfa()
    {
        await UpdateUserAsync(Boran, user => user.FailedLoginAttempts = 3);
        using var session = await SignInAsync(Boran);
        var token = await RequestResetTokenAsync(Boran);
        using var client = Api.CreateApiClient();

        Assert.Equal("Valid", await StateAsync(client, token));
        using var response = await ResetAsync(client, token);
        using var oldSession = await session.MeAsync();
        using var oldPassword = await client.LoginAsync(Boran);
        using var newPassword = await client.LoginAsync(Boran.Email, NewPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPassword.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
        Assert.True((await ApiClient.JsonAsync(newPassword)).GetProperty("requiresMfa").GetBoolean());
        Assert.True((await UserAsync(Boran)).MfaConfirmed);
        Assert.Single(await AuditAsync(AuditActions.PasswordResetRequested));
        Assert.Single(await AuditAsync(AuditActions.PasswordResetCompleted));
        await DeliverEmailsAsync();
        Assert.Contains(Api.Emails.To(Boran.Email), email => email.Subject.Contains("Your password was reset"));
    }

    [Fact]
    public async Task Token_IsStoredHashedAndExpiresAfterFifteenMinutes()
    {
        var token = await RequestResetTokenAsync(Stijn);

        var stored = await WithDatabaseAsync(context => context.PasswordResetTokens.AsNoTracking().SingleAsync());

        Assert.Equal(43, token.Length);
        Assert.NotEqual(token, stored.TokenHash);
        Assert.Equal(TimeSpan.FromMinutes(15), stored.ExpiresAt - stored.CreatedAt);
    }

    [Fact]
    public async Task UsedToken_CannotBeReused()
    {
        var token = await RequestResetTokenAsync(Stijn);
        using var client = Api.CreateApiClient();
        using var first = await ResetAsync(client, token);

        using var second = await ResetAsync(client, token, "Ander-Fictief-Wachtwoord-2");
        using var login = await client.LoginAsync(Stijn.Email, NewPassword);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Equal("Invalid", (await ApiClient.JsonAsync(second)).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal("Invalid", await StateAsync(client, token));
        Assert.Single(await AuditAsync(AuditActions.PasswordResetFailed));
    }

    [Fact]
    public async Task ConcurrentUseOfToken_SucceedsOnce()
    {
        var token = await RequestResetTokenAsync(Stijn);
        var clients = Enumerable.Range(0, 4).Select(_ => Api.CreateApiClient()).ToList();

        var responses = await Task.WhenAll(clients.Select(client => ResetAsync(client, token)));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.OK),
            response => Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task ExpiredToken_IsRejected()
    {
        var token = await RequestResetTokenAsync(Stijn);
        await AgeTokensAsync(TimeSpan.FromMinutes(16));
        using var client = Api.CreateApiClient();

        Assert.Equal("Expired", await StateAsync(client, token));
        using var response = await ResetAsync(client, token);
        using var login = await client.LoginAsync(Stijn);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Expired", (await ApiClient.JsonAsync(response)).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task NewToken_RevokesPreviousToken()
    {
        var first = await RequestResetTokenAsync(Stijn);
        await AgeTokensAsync(TimeSpan.FromMinutes(2));
        var second = await RequestResetTokenAsync(Stijn);
        using var client = Api.CreateApiClient();

        Assert.NotEqual(first, second);
        Assert.Equal("Invalid", await StateAsync(client, first));
        Assert.Equal("Valid", await StateAsync(client, second));
    }

    [Fact]
    public async Task RepeatedRequestWithinOneMinute_SendsOneEmail()
    {
        await RequestResetTokenAsync(Stijn);
        await RequestResetTokenAsync(Stijn);

        Assert.Single(Api.Emails.To(Stijn.Email));
        Assert.Equal(1, await TokenCountAsync());
    }

    [Fact]
    public async Task HourlyLimit_StopsFurtherEmails()
    {
        for (var request = 0; request < 6; request++)
        {
            await RequestResetTokenAsync(Stijn);
            await AgeTokensAsync(TimeSpan.FromMinutes(2));
        }

        Assert.Equal(5, Api.Emails.To(Stijn.Email).Count);
        Assert.Equal(5, await TokenCountAsync());
    }

    [Fact]
    public async Task ForgotPassword_DoesNotRevealWhetherAccountIsEligible()
    {
        await UpdateUserAsync(Mesto, user => user.Status = UserStatus.Inactive);
        var bodies = new List<string>();

        foreach (var email in new[] { Stijn.Email, "unknown@devboyzTest.com", Mesto.Email, Yannick.Email, "   x" })
        {
            using var client = Api.CreateApiClient();
            var started = TimeProvider.System.GetTimestamp();
            using var response = await client.PostAsync("/api/auth/forgot-password", new { email });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(TimeProvider.System.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(740));
            bodies.Add(await response.Content.ReadAsStringAsync());
        }

        await DeliverEmailsAsync();
        Assert.Single(bodies.Distinct());
        Assert.Single(Api.Emails.To(Stijn.Email));
        Assert.Empty(Api.Emails.To(Mesto.Email));
        Assert.Empty(Api.Emails.To(Yannick.Email));
        Assert.Equal(1, await TokenCountAsync());
    }

    [Fact]
    public async Task ForgotPassword_IsRateLimited()
    {
        using var client = Api.CreateApiClient();
        for (var request = 0; request < 5; request++)
        {
            using var allowed = await client.PostAsync("/api/auth/forgot-password", new { email = "unknown@devboyzTest.com" });
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var blocked = await client.PostAsync("/api/auth/forgot-password", new { email = Stijn.Email });

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_RejectsMissingAndOversizedEmail()
    {
        using var client = Api.CreateApiClient();

        using var missing = await client.PostAsync("/api/auth/forgot-password", new { email = "" });
        using var oversized = await client.PostAsync("/api/auth/forgot-password", new { email = new string('a', 255) });

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
    }

    [Theory]
    [InlineData("short", "short")]
    [InlineData("Nieuw-Fictief-Wachtwoord-1", "Ander-Fictief-Wachtwoord-2")]
    [InlineData("                ", "                ")]
    public async Task InvalidNewPassword_DoesNotConsumeToken(string password, string confirmPassword)
    {
        var token = await RequestResetTokenAsync(Stijn);
        using var client = Api.CreateApiClient();

        using var response = await client.PostAsync("/api/auth/reset-password", new { token, password, confirmPassword });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Valid", await StateAsync(client, token));
    }

    [Fact]
    public async Task CurrentPassword_CannotBeReusedAndKeepsTokenValid()
    {
        var token = await RequestResetTokenAsync(Stijn);
        using var client = Api.CreateApiClient();

        using var reused = await ResetAsync(client, token, Stijn.Password);
        var stateAfterReuse = await StateAsync(client, token);
        using var changed = await ResetAsync(client, token);

        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        Assert.Contains("different", (await ApiClient.JsonAsync(reused)).GetProperty("message").GetString());
        Assert.Equal("Valid", stateAfterReuse);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
    }

    [Theory]
    [InlineData("too-short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!")]
    public async Task UnknownToken_IsRejected(string token)
    {
        using var client = Api.CreateApiClient();

        Assert.Equal("Invalid", await StateAsync(client, token));
        using var response = await ResetAsync(client, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task TokenOfDeactivatedAccount_IsRejected()
    {
        var token = await RequestResetTokenAsync(Stijn);
        await UpdateUserAsync(Stijn, user => user.Status = UserStatus.Inactive);
        using var client = Api.CreateApiClient();

        Assert.Equal("Invalid", await StateAsync(client, token));
        using var response = await ResetAsync(client, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static Task<HttpResponseMessage> ResetAsync(ApiClient client, string token, string password = NewPassword) =>
        client.PostAsync("/api/auth/reset-password", new { token, password, confirmPassword = password });

    private static async Task<string?> StateAsync(ApiClient client, string token)
    {
        using var response = await client.PostAsync("/api/auth/reset-password/validate", new { token });
        return (await ApiClient.JsonAsync(response)).GetProperty("state").GetString();
    }

    private Task<int> TokenCountAsync() => WithDatabaseAsync(context => context.PasswordResetTokens.CountAsync());

    private Task AgeTokensAsync(TimeSpan age) => WithDatabaseAsync(async context =>
    {
        foreach (var token in await context.PasswordResetTokens.ToListAsync())
        {
            token.CreatedAt -= age;
            token.ExpiresAt -= age;
        }

        return await context.SaveChangesAsync();
    });
}
