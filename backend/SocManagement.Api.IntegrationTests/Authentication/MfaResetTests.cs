using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class MfaResetTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Reason = "Authenticator device was lost";

    [Fact]
    public async Task Superuser_ResetsMfaAndForcesNewEnrollment()
    {
        var token = await RequestResetTokenAsync(Boran);
        using var target = await SignInAsync(Boran);
        using var pendingTarget = await StartMfaAsync(Boran);
        using var administrator = await SignInAsync(Erim);

        using var response = await ResetAsync(administrator, Boran, NextCodeFor(Erim));
        using var oldSession = await target.MeAsync();
        using var oldPending = await pendingTarget.VerifyMfaAsync(CodeFor(Boran));
        using var tokenState = await administrator.PostAsync("/api/auth/reset-password/validate", new { token });
        var user = await UserAsync(Boran);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldPending.StatusCode);
        Assert.Equal("Invalid", (await ApiClient.JsonAsync(tokenState)).GetProperty("state").GetString());
        Assert.Null(user.MfaSecret);
        Assert.False(user.MfaConfirmed);
        Assert.True(user.MfaEnabled);

        using var relogin = await StartMfaAsync(Boran);
        using var setup = await relogin.GetAsync("/api/auth/mfa/setup");
        var enrollment = await ApiClient.JsonAsync(setup);
        Assert.True(enrollment.GetProperty("setupRequired").GetBoolean());
        Assert.NotEqual(Boran.MfaSecret, enrollment.GetProperty("secret").GetString());

        var audit = Assert.Single(await AuditAsync(AuditActions.MfaReset));
        Assert.Equal(Erim.Name, audit.ActorName);
        Assert.Contains(Reason, audit.Details);
        await DeliverEmailsAsync();
        Assert.Contains(Api.Emails.To(Boran.Email), email => email.Subject.Contains("multi-factor authentication was reset"));
    }

    [Fact]
    public async Task SelfServiceReset_IsDeniedAndAudited()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await ResetAsync(administrator, Erim, NextCodeFor(Erim));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await UserAsync(Erim)).MfaConfirmed);
        var audit = Assert.Single(await AuditAsync(AuditActions.MfaResetDenied));
        Assert.Equal(Erim.Name, audit.ActorName);
        Assert.False(audit.Success);
    }

    [Fact]
    public async Task UsersWithoutSuperuserRole_CannotResetMfa()
    {
        using var manager = await SignInAsync(Stijn);
        using var analyst = await SignInAsync(Boran);

        using var byManager = await ResetAsync(manager, Boran, "123456");
        using var ownByAnalyst = await ResetAsync(analyst, Boran, NextCodeFor(Boran));

        Assert.Equal(HttpStatusCode.Forbidden, byManager.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownByAnalyst.StatusCode);
        Assert.True((await UserAsync(Boran)).MfaConfirmed);
    }

    [Fact]
    public async Task DirectResetPermission_DoesNotReplaceSuperuserRole()
    {
        await WithDatabaseAsync(async context =>
        {
            var user = await context.Users.Include(user => user.DirectPermissions).SingleAsync(user => user.Email == Stijn.Email);
            user.DirectPermissions.Add(await context.Permissions.SingleAsync(permission => permission.Key == Permissions.Users.ResetMfa));
            return await context.SaveChangesAsync();
        });
        using var manager = await SignInAsync(Stijn);

        using var response = await ResetAsync(manager, Boran, "123456");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task WrongAdministratorCode_IsDeniedAndAudited()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await ResetAsync(administrator, Boran, WrongCodeFor(Erim));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((await UserAsync(Boran)).MfaConfirmed);
        Assert.Equal(1, (await UserAsync(Erim)).FailedLoginAttempts);
        Assert.Single(await AuditAsync(AuditActions.MfaResetDenied));
    }

    [Fact]
    public async Task AdministratorCodeUsedForLogin_CannotBeReused()
    {
        using var administrator = await SignInAsync(Erim);

        using var response = await ResetAsync(administrator, Boran, CodeFor(Erim));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((await UserAsync(Boran)).MfaConfirmed);
    }

    [Fact]
    public async Task LockedAdministrator_CannotResetMfa()
    {
        using var administrator = await SignInAsync(Erim);
        await UpdateUserAsync(Erim, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));

        using var response = await ResetAsync(administrator, Boran, NextCodeFor(Erim));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True((await UserAsync(Boran)).MfaConfirmed);
    }

    [Fact]
    public async Task InvalidRequestsAndTargets_AreRejected()
    {
        using var administrator = await SignInAsync(Erim);
        await UpdateUserAsync(Yannick, user => user.Status = UserStatus.Invited);
        var target = (await UserAsync(Boran)).Id;
        var code = NextCodeFor(Erim);

        using var unverified = await administrator.PostAsync($"/api/users/{target}/reset-mfa",
            new { reason = Reason, identityVerified = false, administratorCode = code });
        using var shortReason = await administrator.PostAsync($"/api/users/{target}/reset-mfa",
            new { reason = "short", identityVerified = true, administratorCode = code });
        using var unknown = await administrator.PostAsync($"/api/users/{Guid.NewGuid()}/reset-mfa",
            new { reason = Reason, identityVerified = true, administratorCode = code });
        using var invited = await ResetAsync(administrator, Yannick, code);

        Assert.Equal(HttpStatusCode.BadRequest, unverified.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, shortReason.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, invited.StatusCode);
    }

    private async Task<HttpResponseMessage> ResetAsync(ApiClient client, TestData.TestAccount target, string code) =>
        await client.PostAsync($"/api/users/{(await UserAsync(target)).Id}/reset-mfa",
            new { reason = Reason, identityVerified = true, administratorCode = code });
}
