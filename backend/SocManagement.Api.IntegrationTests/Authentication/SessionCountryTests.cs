using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.Auth;
using SocManagement.Api.IntegrationTests.Fixtures;

namespace SocManagement.Api.IntegrationTests.Authentication;

public sealed class SessionCountryTests(SqlServerFixture database) : AuthenticationTest(database)
{
    private const string Secret = "fictional-signing-secret";

    protected override void ConfigureServices(IServiceCollection services) =>
        services.PostConfigure<NetlifyProxyOptions>(options => options.SigningSecret = Secret);

    [Theory]
    [InlineData("NL", true, "NL")]
    [InlineData("nl", true, "NL")]
    [InlineData("NL", false, null)]
    [InlineData(null, true, null)]
    [InlineData("XX", true, null)]
    [InlineData("Netherlands", true, null)]
    [InlineData("1!", true, null)]
    public async Task SignIn_StoresOnlyAValidCountryFromASignedRequest(string? country, bool signed, string? expected)
    {
        using var client = Api.CreateApiClient();
        var headers = new List<(string, string)>();
        if (country is not null)
        {
            headers.Add(("X-Country", country));
        }
        if (signed)
        {
            headers.Add(("x-nf-sign", Signature()));
        }

        using var response = await client.SendAsync(HttpMethod.Post, "/api/auth/login",
            new { email = Stijn.Email, password = Stijn.Password }, [.. headers]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expected, await WithDatabaseAsync(context => context.UserSessions
            .Where(s => s.User.Email == Stijn.Email).Select(s => s.Country).SingleAsync()));
    }

    private static string Signature()
    {
        var content = $"{Encode("""{"alg":"HS256"}""")}.{Encode("{}")}";
        return $"{content}.{WebEncoders.Base64UrlEncode(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(content)))}";
    }

    private static string Encode(string value) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(value));
}
