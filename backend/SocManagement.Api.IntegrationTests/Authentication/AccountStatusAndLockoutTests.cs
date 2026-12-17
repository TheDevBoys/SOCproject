using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class AccountStatusAndLockoutTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string WrongPassword = "Wrong-password-123";

    [Fact]
    public async Task FifthFailedPassword_LocksAccountForFifteenMinutes()
    {
        await FailLoginsAsync(4);
        Assert.Null((await UserAsync(Stijn)).LockedUntil);

        await FailLoginsAsync(1);
        var user = await UserAsync(Stijn);
        using var client = Api.CreateApiClient();
        using var response = await client.LoginAsync(Stijn);

        Assert.InRange(user.LockedUntil!.Value, DateTime.UtcNow.AddMinutes(14), DateTime.UtcNow.AddMinutes(15));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(await AuditAsync(AuditActions.AccountLocked));
    }

    [Fact]
    public async Task ConcurrentFailedPasswords_AreAllCounted()
    {
        var clients = Enumerable.Range(0, 5).Select(_ => Api.CreateApiClient()).ToList();

        await Task.WhenAll(clients.Select(client => client.LoginAsync(Stijn.Email, WrongPassword)));

        var user = await UserAsync(Stijn);
        Assert.Equal(5, user.FailedLoginAttempts);
        Assert.NotNull(user.LockedUntil);
    }

    [Fact]
    public async Task SuccessfulLogin_ResetsFailedAttempts()
    {
        await FailLoginsAsync(4);

        using var client = await SignInAsync(Stijn);

        Assert.Equal(0, (await UserAsync(Stijn)).FailedLoginAttempts);
    }

    [Fact]
    public async Task ExpiredLock_AllowsLoginAndIsCleared()
    {
        await UpdateUserAsync(Stijn, user =>
        {
            user.FailedLoginAttempts = 5;
            user.LockedUntil = DateTime.UtcNow.AddSeconds(-1);
        });

        using var client = await SignInAsync(Stijn);

        var user = await UserAsync(Stijn);
        Assert.Equal(0, user.FailedLoginAttempts);
        Assert.Null(user.LockedUntil);
    }

    [Fact]
    public async Task FailedMfaCodeAfterExpiredLock_StartsNewCount()
    {
        await UpdateUserAsync(Boran, user =>
        {
            user.FailedLoginAttempts = 5;
            user.LockedUntil = DateTime.UtcNow.AddSeconds(-1);
        });
        using var client = await StartMfaAsync(Boran);

        using var failed = await client.VerifyMfaAsync(WrongCodeFor(Boran));

        var user = await UserAsync(Boran);
        Assert.Equal(1, user.FailedLoginAttempts);
        Assert.Null(user.LockedUntil);
    }

    [Fact]
    public async Task FifthFailedMfaCode_LocksAccount()
    {
        using var client = await StartMfaAsync(Boran);
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await client.VerifyMfaAsync(WrongCodeFor(Boran));
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        using var response = await client.VerifyMfaAsync(CodeFor(Boran));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotNull((await UserAsync(Boran)).LockedUntil);
    }

    [Fact]
    public async Task RepeatingPasswordStep_DoesNotResetFailedMfaAttempts()
    {
        using (var first = await StartMfaAsync(Boran))
        {
            for (var attempt = 0; attempt < 4; attempt++)
            {
                using var failed = await first.VerifyMfaAsync(WrongCodeFor(Boran));
            }
        }

        using var second = await StartMfaAsync(Boran);
        using var fifth = await second.VerifyMfaAsync(WrongCodeFor(Boran));

        Assert.NotNull((await UserAsync(Boran)).LockedUntil);
    }

    [Fact]
    public async Task CompletedMfa_ResetsFailedAttempts()
    {
        using var client = await StartMfaAsync(Boran);
        using var failed = await client.VerifyMfaAsync(WrongCodeFor(Boran));

        using var verified = await client.VerifyMfaAsync(CodeFor(Boran));

        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Equal(0, (await UserAsync(Boran)).FailedLoginAttempts);
    }

    [Fact]
    public async Task DeactivatingAccount_EndsSessionImmediately()
    {
        using var administrator = await SignInAsync(Erim);
        using var target = await SignInAsync(Stijn);
        var id = (await UserAsync(Stijn)).Id;

        using var deactivated = await administrator.PutAsync($"/api/users/{id}/status", new { status = "Inactive" });
        using var afterDeactivation = await target.MeAsync();
        using var reactivated = await administrator.PutAsync($"/api/users/{id}/status", new { status = "Active" });
        using var afterReactivation = await target.MeAsync();

        Assert.Equal(HttpStatusCode.NoContent, deactivated.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterDeactivation.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, reactivated.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReactivation.StatusCode);
    }

    private async Task FailLoginsAsync(int count)
    {
        for (var attempt = 0; attempt < count; attempt++)
        {
            using var client = Api.CreateApiClient();
            using var response = await client.LoginAsync(Stijn.Email, WrongPassword);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }
}
