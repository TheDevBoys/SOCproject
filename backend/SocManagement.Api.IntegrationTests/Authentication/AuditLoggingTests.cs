using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class AuditLoggingTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task SuccessfulLoginAndLogout_AreAttributedToUser()
    {
        using var client = await SignInAsync(Boran);
        using var logout = await client.PostAsync("/api/auth/logout");
        var user = await UserAsync(Boran);

        foreach (var action in new[] { AuditActions.LoginSuccessful, AuditActions.Logout })
        {
            var entry = Assert.Single(await AuditAsync(action));
            Assert.Equal(user.Id, entry.ActorId);
            Assert.Equal(Boran.Name, entry.ActorName);
            Assert.Equal(AuditCategory.Authentication, entry.Category);
            Assert.Equal(client.RemoteIp, entry.IpAddress);
            Assert.True(entry.Success);
        }
    }

    [Fact]
    public async Task FailedLogins_RecordReasonWithoutSecrets()
    {
        await UpdateUserAsync(Boran, user => user.Status = UserStatus.Inactive);
        await UpdateUserAsync(Mesto, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));
        using var client = Api.CreateApiClient();

        using var unknown = await client.LoginAsync("unknown@devboyzTest.com", "Wrong-password-123");
        using var wrong = await client.LoginAsync(Stijn.Email, "Wrong-password-123");
        using var inactive = await client.LoginAsync(Boran);
        using var locked = await client.LoginAsync(Mesto);
        var entries = await AuditAsync(AuditActions.LoginFailed);

        Assert.Equal(["Unknown account", "Invalid password", "Account not active", "Account locked"],
            entries.Select(entry => entry.Details));
        Assert.All(entries, entry =>
        {
            Assert.False(entry.Success);
            Assert.Null(entry.ActorId);
            Assert.DoesNotContain("Wrong-password-123", $"{entry.Details}{entry.TargetName}{entry.TargetId}");
            Assert.DoesNotContain("unknown@devboyzTest.com", $"{entry.Details}{entry.TargetName}{entry.TargetId}");
        });
    }

    [Fact]
    public async Task FailedMfa_IsAuditedWithoutCodeAndWithoutSuccessfulLogin()
    {
        using var client = await StartMfaAsync(Boran);
        var code = WrongCodeFor(Boran);

        using var response = await client.VerifyMfaAsync(code);
        var entry = Assert.Single(await AuditAsync(AuditActions.MfaVerificationFailed));

        Assert.Equal(Boran.Name, entry.TargetName);
        Assert.DoesNotContain(code, entry.Details);
        Assert.Empty(await AuditAsync(AuditActions.LoginSuccessful));
    }

    [Fact]
    public async Task ControlCharactersInResetReason_AreRemoved()
    {
        using var administrator = await SignInAsync(Erim);
        var id = (await UserAsync(Boran)).Id;

        using var response = await administrator.PostAsync($"/api/users/{id}/reset-mfa",
            new { reason = "Lost device\r\nforged entry", identityVerified = true, administratorCode = NextCodeFor(Erim) });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(Assert.Single(await AuditAsync(AuditActions.MfaReset)).Details!, char.IsControl);
    }
}
