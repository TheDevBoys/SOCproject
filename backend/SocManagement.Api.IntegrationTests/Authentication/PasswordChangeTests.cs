using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class PasswordChangeTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string NewPassword = "Nieuw-Fictief-Wachtwoord-1";

    [Fact]
    public async Task Change_KeepsCurrentSessionAndInvalidatesEverythingElse()
    {
        var token = await RequestResetTokenAsync(Boran);
        using var other = await SignInAsync(Boran);
        using var pending = await StartMfaAsync(Boran);
        using var current = await SignInAsync(Boran);
        var oldCookie = current.Cookies[ApiClient.SessionCookie];

        using var response = await ChangeAsync(current, Boran.Password, NewPassword);
        using var currentAfter = await current.MeAsync();
        using var otherAfter = await other.MeAsync();
        using var pendingAfter = await pending.VerifyMfaAsync(NextCodeFor(Boran));
        using var replayed = Api.CreateApiClient();
        replayed.Cookies[ApiClient.SessionCookie] = oldCookie;
        using var replay = await replayed.MeAsync();
        using var tokenState = await replayed.PostAsync("/api/auth/reset-password/validate", new { token });
        using var fresh = Api.CreateApiClient();
        using var oldLogin = await fresh.LoginAsync(Boran);
        using var newLogin = await fresh.LoginAsync(Boran.Email, NewPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, currentAfter.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherAfter.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, pendingAfter.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal("Invalid", (await ApiClient.JsonAsync(tokenState)).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(Boran.Name, Assert.Single(await AuditAsync(AuditActions.PasswordChanged)).ActorName);
        await DeliverEmailsAsync();
        Assert.Contains(Api.Emails.To(Boran.Email), email => email.Subject.Contains("Your password was changed"));
    }

    [Fact]
    public async Task WrongCurrentPassword_IsRejectedCountedAndAudited()
    {
        using var client = await SignInAsync(Stijn);

        using var response = await ChangeAsync(client, "Wrong-password-123", NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(1, (await UserAsync(Stijn)).FailedLoginAttempts);
        Assert.Single(await AuditAsync(AuditActions.PasswordChangeFailed));
    }

    [Theory]
    [InlineData("short", "short")]
    [InlineData("Nieuw-Fictief-Wachtwoord-1", "Ander-Fictief-Wachtwoord-2")]
    [InlineData("                ", "                ")]
    public async Task InvalidNewPassword_IsRejected(string password, string confirmation)
    {
        using var client = await SignInAsync(Stijn);

        using var response = await client.PostAsync("/api/auth/change-password",
            new { currentPassword = Stijn.Password, newPassword = password, confirmNewPassword = confirmation });
        using var login = await Api.CreateApiClient().LoginAsync(Stijn);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task CurrentPassword_CannotBeReusedAsNewPassword()
    {
        using var other = await SignInAsync(Stijn);
        using var client = await SignInAsync(Stijn);

        using var response = await ChangeAsync(client, Stijn.Password, Stijn.Password);
        using var otherAfter = await other.MeAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("different", (await ApiClient.JsonAsync(response)).GetProperty("message").GetString());
        Assert.Equal(HttpStatusCode.OK, otherAfter.StatusCode);
        Assert.Empty(await AuditAsync(AuditActions.PasswordChanged));
    }

    [Fact]
    public async Task LockedAccount_CannotChangePassword()
    {
        using var client = await SignInAsync(Stijn);
        await UpdateUserAsync(Stijn, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));

        using var response = await ChangeAsync(client, Stijn.Password, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousAndPendingUsers_CannotChangePassword()
    {
        using var anonymous = Api.CreateApiClient();
        using var pending = await StartMfaAsync(Boran);

        using var anonymousResponse = await ChangeAsync(anonymous, Boran.Password, NewPassword);
        using var pendingResponse = await ChangeAsync(pending, Boran.Password, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymousResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, pendingResponse.StatusCode);
    }

    [Fact]
    public async Task Attempts_AreRateLimitedPerUser()
    {
        using var client = await SignInAsync(Stijn);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var allowed = await ChangeAsync(client, Stijn.Password, "short");
            Assert.Equal(HttpStatusCode.BadRequest, allowed.StatusCode);
        }

        using var blocked = await ChangeAsync(client, Stijn.Password, NewPassword);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
    }

    private static Task<HttpResponseMessage> ChangeAsync(ApiClient client, string currentPassword, string newPassword) =>
        client.PostAsync("/api/auth/change-password", new { currentPassword, newPassword, confirmNewPassword = newPassword });
}
