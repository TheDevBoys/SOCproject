using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocManagement.Api.Auth;

namespace SocManagement.Api.UnitTests.Auth;

public class NetlifyProxyMiddlewareTests
{
    private const string Secret = "fictional-signing-secret";
    private const string ClientIp = "203.0.113.7";
    private static readonly long Future = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds();

    [Fact]
    public async Task ValidSignature_TrustsForwardedClientAddress()
    {
        var result = await InvokeAsync(Sign("""{"alg":"HS256"}""", $$"""{"exp":{{Future}}}"""));

        Assert.True(result.Forwarded);
        Assert.Equal(ClientIp, result.RemoteIp);
    }

    [Fact]
    public async Task ValidSignatureWithoutExpiration_IsAccepted() =>
        Assert.True((await InvokeAsync(Sign("""{"alg":"HS256"}""", "{}"))).Forwarded);

    public static TheoryData<string?> InvalidSignatures => new()
    {
        null,
        "",
        "a.b",
        "a.b.c!",
        "a.b.c",
        Sign("""{"alg":"HS256"}""", "{}", "other-secret"),
        Sign("""{"alg":"none"}""", "{}"),
        Sign("[]", "{}"),
        Sign("""{"alg":"HS256"}""", "[]"),
        Sign("""{"alg":"HS256"}""", "not-json"),
        Sign("""{"alg":"HS256"}""", """{"exp":1}""")
    };

    [Theory]
    [MemberData(nameof(InvalidSignatures))]
    public async Task InvalidSignature_IsRejectedWhenRequired(string? signature)
    {
        var result = await InvokeAsync(signature);

        Assert.False(result.Forwarded);
        Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
    }

    [Fact]
    public async Task InvalidSignature_WhenOptional_DoesNotTrustForwardedAddress()
    {
        var result = await InvokeAsync("a.b.c", required: false);

        Assert.True(result.Forwarded);
        Assert.NotEqual(ClientIp, result.RemoteIp);
    }

    [Fact]
    public async Task MissingSecret_PassesRequestThroughUnchanged()
    {
        var result = await InvokeAsync(null, secret: null);

        Assert.True(result.Forwarded);
        Assert.NotEqual(ClientIp, result.RemoteIp);
    }

    [Theory]
    [InlineData("GET", true)]
    [InlineData("HEAD", true)]
    [InlineData("POST", false)]
    public async Task HealthCheck_IsReachableWithoutSignatureForReadsOnly(string method, bool forwarded) =>
        Assert.Equal(forwarded, (await InvokeAsync(null, method: method, path: "/health")).Forwarded);

    private static async Task<(bool Forwarded, int StatusCode, string RemoteIp)> InvokeAsync(string? signature,
        bool required = true, string? secret = Secret, string method = "POST", string path = "/api/auth/login")
    {
        var forwarded = false;
        var middleware = new NetlifyProxyMiddleware(
            _ =>
            {
                forwarded = true;
                return Task.CompletedTask;
            },
            Options.Create(new NetlifyProxyOptions { SigningSecret = secret, RequireSignature = required }),
            NullLoggerFactory.Instance);
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Headers["X-Forwarded-For"] = ClientIp;
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        if (signature is not null)
        {
            context.Request.Headers["x-nf-sign"] = signature;
        }

        await middleware.InvokeAsync(context);
        return (forwarded, context.Response.StatusCode, context.Connection.RemoteIpAddress!.ToString());
    }

    private static string Sign(string header, string payload, string secret = Secret)
    {
        var content = $"{Encode(Encoding.UTF8.GetBytes(header))}.{Encode(Encoding.UTF8.GetBytes(payload))}";
        return $"{content}.{Encode(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(content)))}";
    }

    private static string Encode(byte[] value) => WebEncoders.Base64UrlEncode(value);
}
