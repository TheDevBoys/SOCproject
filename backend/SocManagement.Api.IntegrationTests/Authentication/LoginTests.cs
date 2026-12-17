using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class LoginTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task Login_WithoutMfa_CreatesSessionAndReturnsProfile()
    {
        using var client = await SignInAsync(Stijn);

        using var response = await client.MeAsync();
        var profile = await ApiClient.JsonAsync(response);

        Assert.Equal(Stijn.Name, profile.GetProperty("name").GetString());
        Assert.Equal(Stijn.Email, profile.GetProperty("email").GetString());
        Assert.Equal(Stijn.Role, profile.GetProperty("role").GetString());
        Assert.False(profile.GetProperty("mfaEnabled").GetBoolean());
        Assert.Equal(1, profile.GetProperty("customerAccessCount").GetInt32());
        Assert.NotNull((await UserAsync(Stijn)).LastSignIn);
        Assert.Single(await SessionsAsync(Stijn));
    }

    [Fact]
    public async Task Login_AcceptsEmailInDifferentCase()
    {
        using var client = Api.CreateApiClient();

        using var response = await client.LoginAsync(Stijn.Email.ToUpperInvariant(), Stijn.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_FailuresAreIndistinguishable()
    {
        await UpdateUserAsync(Boran, user => user.Status = UserStatus.Inactive);
        await UpdateUserAsync(Yannick, user => user.Status = UserStatus.Invited);
        await UpdateUserAsync(Mesto, user => user.LockedUntil = DateTime.UtcNow.AddMinutes(10));
        var attempts = new[]
        {
            ("unknown@devboyzTest.com", Stijn.Password),
            (Stijn.Email, "Wrong-password-123"),
            (Stijn.Email, Erim.Password),
            (Boran.Email, Boran.Password),
            (Yannick.Email, Yannick.Password),
            (Mesto.Email, Mesto.Password)
        };
        var bodies = new List<string>();

        foreach (var (email, password) in attempts)
        {
            using var client = Api.CreateApiClient();
            using var response = await client.LoginAsync(email, password);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Empty(client.Cookies);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }

        Assert.Single(bodies.Distinct());
    }

    [Theory]
    [InlineData("", "Password-12345")]
    [InlineData("not-an-email", "Password-12345")]
    [InlineData("stijn.korkmaz@devboyzTest.com", "")]
    [InlineData(null, null)]
    public async Task Login_RejectsInvalidInput(string? email, string? password)
    {
        using var client = Api.CreateApiClient();

        using var response = await client.PostAsync("/api/auth/login", new { email, password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(client.Cookies);
    }

    [Fact]
    public async Task Login_TreatsSqlInjectionAsPlainInput()
    {
        using var client = Api.CreateApiClient();

        using var response = await client.LoginAsync("a'OR'1'='1@devboyzTest.com", "' OR 1=1 --");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_IsRateLimitedPerClientAddress()
    {
        using var client = Api.CreateApiClient();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            using var allowed = await client.LoginAsync("unknown@devboyzTest.com", "Wrong-password-123");
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var blocked = await client.LoginAsync(Stijn);
        using var other = Api.CreateApiClient();
        using var unaffected = await other.LoginAsync(Stijn);

        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
    }

    [Fact]
    public async Task Login_AgainOnSameDevice_RevokesPreviousSession()
    {
        using var client = await SignInAsync(Stijn);
        var firstCookie = client.Cookies[ApiClient.SessionCookie];

        using var second = await client.LoginAsync(Stijn);
        using var stolen = Api.CreateApiClient();
        stolen.Cookies[ApiClient.SessionCookie] = firstCookie;
        using var response = await stolen.MeAsync();

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(await SessionsAsync(Stijn), session => session.RevokedAt == null);
    }
}
