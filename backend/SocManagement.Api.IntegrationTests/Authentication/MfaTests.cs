using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class MfaTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Setup = "/api/auth/mfa/setup";

    [Fact]
    public async Task Enrollment_ReturnsStableSecretAndCompletesWithRealCode()
    {
        using var client = await StartMfaAsync(Yannick);
        using var firstSetup = await client.GetAsync(Setup);
        using var secondSetup = await client.GetAsync(Setup);
        var setup = await ApiClient.JsonAsync(firstSetup);
        var secret = setup.GetProperty("secret").GetString()!;

        Assert.True(setup.GetProperty("setupRequired").GetBoolean());
        Assert.Contains(secret, setup.GetProperty("qrCodeUri").GetString());
        Assert.Equal(secret, (await ApiClient.JsonAsync(secondSetup)).GetProperty("secret").GetString());
        Assert.False((await UserAsync(Yannick)).MfaConfirmed);

        using var verified = await client.VerifyMfaAsync(TotpCodes.At(secret, Api.Clock.GetUtcNow()));
        using var me = await client.MeAsync();
        var user = await UserAsync(Yannick);

        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.True(user.MfaConfirmed);
        Assert.DoesNotContain(secret, user.MfaSecret);
        Assert.Single(await AuditAsync(AuditActions.MfaConfigured));
    }

    [Fact]
    public async Task Enrollment_WithWrongCode_StaysUnconfirmed()
    {
        using var client = await StartMfaAsync(Yannick);
        using var setup = await client.GetAsync(Setup);
        var secret = (await ApiClient.JsonAsync(setup)).GetProperty("secret").GetString()!;

        using var response = await client.VerifyMfaAsync(TotpCodes.Wrong(secret, Api.Clock.GetUtcNow()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False((await UserAsync(Yannick)).MfaConfirmed);
        Assert.Empty(await SessionsAsync(Yannick));
    }

    [Fact]
    public async Task Verify_BeforeSetup_IsRejected()
    {
        using var client = await StartMfaAsync(Yannick);

        using var response = await client.VerifyMfaAsync("123456");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Setup_ForEnrolledAccount_DoesNotRevealSecret()
    {
        using var client = await StartMfaAsync(Boran);

        using var response = await client.GetAsync(Setup);
        var setup = await ApiClient.JsonAsync(response);

        Assert.False(setup.GetProperty("setupRequired").GetBoolean());
        Assert.Equal("", setup.GetProperty("secret").GetString());
        Assert.Equal("", setup.GetProperty("qrCodeUri").GetString());
    }

    [Fact]
    public async Task Setup_WhenLockedDuringPendingMfa_IsRejected()
    {
        using var client = await StartMfaAsync(Yannick);
        await UpdateUserAsync(Yannick, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));

        using var response = await client.GetAsync(Setup);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(-1, HttpStatusCode.OK)]
    [InlineData(0, HttpStatusCode.OK)]
    [InlineData(1, HttpStatusCode.OK)]
    [InlineData(-2, HttpStatusCode.Unauthorized)]
    [InlineData(2, HttpStatusCode.Unauthorized)]
    public async Task Verify_AcceptsOnlyCodesWithinOneTimeStep(int stepOffset, HttpStatusCode expected)
    {
        using var client = await StartMfaAsync(Boran);

        using var response = await client.VerifyMfaAsync(
            TotpCodes.At(Boran.MfaSecret!, Api.Clock.GetUtcNow().AddSeconds(30 * stepOffset)));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Verify_RejectsReusedAndOlderCodes()
    {
        var previous = CodeFor(Boran);
        var current = NextCodeFor(Boran);
        using var first = await StartMfaAsync(Boran);
        using var accepted = await first.VerifyMfaAsync(current);
        using var second = await StartMfaAsync(Boran);

        using var reused = await second.VerifyMfaAsync(current);
        using var older = await second.VerifyMfaAsync(previous);

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, older.StatusCode);
    }

    [Fact]
    public async Task Verify_ConcurrentUseOfOneCode_CreatesOneSession()
    {
        var clients = new List<ApiClient>();
        for (var i = 0; i < 4; i++)
        {
            clients.Add(await StartMfaAsync(Boran));
        }

        var responses = await Task.WhenAll(clients.Select(client => client.VerifyMfaAsync(CodeFor(Boran))));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(await SessionsAsync(Boran));
    }

    [Fact]
    public async Task Verify_RejectsCodeOfAnotherAccount()
    {
        using var client = await StartMfaAsync(Boran);

        using var response = await client.VerifyMfaAsync(CodeFor(Erim));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("123456\n")]
    public async Task Verify_RejectsMalformedCodes(string code)
    {
        using var client = await StartMfaAsync(Boran);

        using var response = await client.VerifyMfaAsync(code);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PendingMfa_GivesNoAccessToProtectedEndpoints()
    {
        using var client = await StartMfaAsync(Erim);
        Assert.False(client.Cookies.ContainsKey(ApiClient.SessionCookie));

        foreach (var path in new[] { "/api/auth/me", "/api/auth/sessions", "/api/users", "/api/customers" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        Assert.Empty(await SessionsAsync(Erim));
        Assert.Null((await UserAsync(Erim)).LastSignIn);
        Assert.Empty(await AuditAsync(AuditActions.LoginSuccessful));
    }

    [Fact]
    public async Task PendingCookie_CannotBeUsedAsSessionCookie()
    {
        using var client = await StartMfaAsync(Boran);
        client.Cookies[ApiClient.SessionCookie] = client.Cookies[ApiClient.MfaCookie];

        using var response = await client.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PendingMfa_ExpiresAfterFiveMinutes()
    {
        using var client = await StartMfaAsync(Boran);
        Api.Clock.Advance(TimeSpan.FromMinutes(4));
        using var stillValid = await client.GetAsync(Setup);
        Api.Clock.Advance(TimeSpan.FromMinutes(2));

        using var expired = await client.VerifyMfaAsync(CodeFor(Boran));

        Assert.Equal(HttpStatusCode.OK, stillValid.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    [Fact]
    public async Task PendingMfa_IsInvalidatedBySecurityStampChangeAndDeactivation()
    {
        using var changed = await StartMfaAsync(Boran);
        using var deactivated = await StartMfaAsync(Mesto);
        await UpdateUserAsync(Boran, user => user.SecurityStamp = "changed");
        await UpdateUserAsync(Mesto, user => user.Status = UserStatus.Inactive);

        using var afterChange = await changed.VerifyMfaAsync(CodeFor(Boran));
        using var afterDeactivation = await deactivated.VerifyMfaAsync(CodeFor(Mesto));

        Assert.Equal(HttpStatusCode.Unauthorized, afterChange.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterDeactivation.StatusCode);
    }

    [Fact]
    public async Task MfaEndpoints_RequirePendingLogin()
    {
        using var anonymous = Api.CreateApiClient();
        using var signedIn = await SignInAsync(Boran);

        using var setup = await anonymous.GetAsync(Setup);
        using var verify = await anonymous.VerifyMfaAsync("123456");
        using var setupAfterLogin = await signedIn.GetAsync(Setup);

        Assert.Equal(HttpStatusCode.Unauthorized, setup.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, verify.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, setupAfterLogin.StatusCode);
    }

    // Na het aanzetten van de Key Vault komt er een nieuwe, beschermde sleutel. Geheimen onder de oude sleutel
    // worden bij de eerstvolgende login met de nieuwe versleuteld.
    [Fact]
    public async Task SecretUnderOlderKey_IsProtectedWithTheCurrentKeyOnUse()
    {
        var before = (await UserAsync(Boran)).MfaSecret!;
        // Nieuwer dan de huidige sleutel en al actief, ook als Data Protection de testklok gebruikt.
        var now = DateTimeOffset.UtcNow;
        Api.Services.GetRequiredService<IKeyManager>().CreateNewKey(now, now.AddDays(90));
        Api.Clock.Advance(TimeSpan.FromMinutes(1));

        using var client = await SignInAsync(Boran);

        var after = (await UserAsync(Boran)).MfaSecret!;
        var protector = (IPersistedDataProtector)Api.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("SocManagement.MfaSecrets.v1");
        protector.DangerousUnprotect(WebEncoders.Base64UrlDecode(before), false, out var beforeNeedsNewKey, out _);
        var secret = protector.DangerousUnprotect(WebEncoders.Base64UrlDecode(after), false, out var afterNeedsNewKey, out _);

        Assert.True(beforeNeedsNewKey);
        Assert.False(afterNeedsNewKey);
        Assert.Equal(Boran.MfaSecret, System.Text.Encoding.UTF8.GetString(secret));
    }

    [Fact]
    public async Task LegacyPlaintextSecret_IsEncryptedOnUse()
    {
        await UpdateUserAsync(Boran, user => user.MfaSecret = Boran.MfaSecret);

        using var client = await SignInAsync(Boran);

        var stored = (await UserAsync(Boran)).MfaSecret!;
        Assert.DoesNotContain(Boran.MfaSecret!, stored);
        Assert.True(stored.Length > 64);
    }

    [Fact]
    public async Task UnreadableSecret_IsRejected()
    {
        await UpdateUserAsync(Boran, user => user.MfaSecret = "not a protected value");
        using var client = await StartMfaAsync(Boran);

        using var response = await client.VerifyMfaAsync(CodeFor(Boran));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
