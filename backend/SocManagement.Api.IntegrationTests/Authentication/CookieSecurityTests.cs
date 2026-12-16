using System.Net;
using Microsoft.EntityFrameworkCore;
using SocManagement.Api.Auth;
using SocManagement.Api.Enums;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.Helpers;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class CookieSecurityTests(SqlServerFixture database) : AuthenticationTest(database)
{
    [Fact]
    public async Task AuthenticationCookies_AreSecureHttpOnlyAndSameSite()
    {
        using var client = Api.CreateApiClient();
        using var pending = await client.LoginAsync(Boran);
        using var signedIn = await client.VerifyMfaAsync(CodeFor(Boran));

        var cookies = ApiClient.SetCookies(pending).Concat(ApiClient.SetCookies(signedIn))
            .Where(cookie => cookie.Value.Length > 0).ToList();

        Assert.Equal([ApiClient.MfaCookie, ApiClient.SessionCookie], cookies.Select(cookie => cookie.Name.ToString()).Order());
        Assert.All(cookies, cookie =>
        {
            Assert.True(cookie.Secure);
            Assert.True(cookie.HttpOnly);
            Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
            Assert.False(cookie.Domain.HasValue);
            Assert.Equal("/", cookie.Path.ToString());
        });
        Assert.False(client.Cookies.ContainsKey(ApiClient.MfaCookie));
    }

    [Fact]
    public async Task TamperedCookie_IsRejected()
    {
        using var client = await SignInAsync(Stijn);
        var cookie = client.Cookies[ApiClient.SessionCookie].ToCharArray();
        cookie[cookie.Length / 2] = cookie[cookie.Length / 2] == 'A' ? 'B' : 'A';
        client.Cookies[ApiClient.SessionCookie] = new string(cookie);

        using var response = await client.MeAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example", null, HttpStatusCode.Forbidden)]
    [InlineData("https://evil.example", "cross-site", HttpStatusCode.Forbidden)]
    [InlineData(null, "cross-site", HttpStatusCode.Forbidden)]
    [InlineData(null, "same-site", HttpStatusCode.Forbidden)]
    [InlineData(AuthApiFactory.FrontendOrigin, "cross-site", HttpStatusCode.NoContent)]
    [InlineData(AuthApiFactory.FrontendOrigin, null, HttpStatusCode.NoContent)]
    [InlineData(null, "same-origin", HttpStatusCode.NoContent)]
    public async Task StateChangesWithCookies_RequireTrustedOrigin(string? origin, string? fetchSite, HttpStatusCode expected)
    {
        using var client = await SignInAsync(Stijn);
        var headers = new[] { ("Origin", origin), ("Sec-Fetch-Site", fetchSite) }
            .Where(header => header.Item2 is not null).Select(header => (header.Item1, header.Item2!)).ToArray();

        using var response = await client.SendAsync(HttpMethod.Post, "/api/auth/logout", null, headers);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(expected == HttpStatusCode.Forbidden, Assert.Single(await SessionsAsync(Stijn)).RevokedAt is null);
    }

    [Fact]
    public async Task Cors_AllowsCredentialsForFrontendOnly()
    {
        using var client = Api.CreateApiClient();

        using var trusted = await client.SendAsync(HttpMethod.Get, "/health", null, ("Origin", AuthApiFactory.FrontendOrigin));
        using var untrusted = await client.SendAsync(HttpMethod.Get, "/health", null, ("Origin", "https://evil.example"));

        Assert.Equal(AuthApiFactory.FrontendOrigin, trusted.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False(untrusted.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Responses_ContainSecurityHeaders()
    {
        using var client = Api.CreateApiClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }
}
