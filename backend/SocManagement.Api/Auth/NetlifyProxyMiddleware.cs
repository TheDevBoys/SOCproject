using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace SocManagement.Api.Auth;

public class NetlifyProxyMiddleware
{
    private readonly RequestDelegate _next;
    public const string CountryItem = "NetlifyCountry";

    private readonly NetlifyProxyOptions _options;
    private readonly ForwardedHeadersMiddleware _forwardedHeaders;

    public NetlifyProxyMiddleware(
        RequestDelegate next,
        IOptions<NetlifyProxyOptions> options,
        ILoggerFactory loggerFactory)
    {
        _next = next;
        _options = options.Value;

        var forwardedOptions = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 2
        };
        forwardedOptions.KnownProxies.Clear();
        forwardedOptions.KnownIPNetworks.Clear();
        _forwardedHeaders = new ForwardedHeadersMiddleware(next, loggerFactory, Options.Create(forwardedOptions));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (string.IsNullOrEmpty(_options.SigningSecret))
        {
            await _next(context);
            return;
        }

        var signatures = context.Request.Headers["x-nf-sign"];
        if (signatures.Count == 1 && IsValidSignature(signatures[0], _options.SigningSecret))
        {
            context.Items[CountryItem] = CountryCode(context.Request.Headers["X-Country"]);
            await _forwardedHeaders.Invoke(context);
            return;
        }

        var isHealthRequest =
            (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)) &&
            string.Equals(context.Request.Path.Value, "/health", StringComparison.OrdinalIgnoreCase);

        if (_options.RequireSignature && !isHealthRequest)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "Requests must go through the frontend." });
            return;
        }

        await _next(context);
    }

    private static string? CountryCode(StringValues values)
    {
        var code = values.Count == 1 ? values[0]?.Trim().ToUpperInvariant() : null;
        return code is { Length: 2 } && code.All(char.IsAsciiLetterUpper) && code != "XX" ? code : null;
    }

    private static bool IsValidSignature(string? token, string secret)
    {
        if (string.IsNullOrEmpty(token))
        {
            return false;
        }

        var parts = token.Split('.');
        if (parts.Length != 3 || parts.Any(part => part.Length == 0 ||
            part.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-' && character != '_')))
        {
            return false;
        }

        try
        {
            var headerBytes = DecodeBase64Url(parts[0]);
            var payloadBytes = DecodeBase64Url(parts[1]);
            var signature = DecodeBase64Url(parts[2]);
            var expectedSignature = HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret),
                Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"));

            if (!CryptographicOperations.FixedTimeEquals(signature, expectedSignature))
            {
                return false;
            }

            using var header = JsonDocument.Parse(headerBytes);
            if (header.RootElement.ValueKind != JsonValueKind.Object ||
                !header.RootElement.TryGetProperty("alg", out var algorithm) ||
                algorithm.ValueKind != JsonValueKind.String || algorithm.GetString() != "HS256")
            {
                return false;
            }

            using var payload = JsonDocument.Parse(payloadBytes);
            if (payload.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (payload.RootElement.TryGetProperty("exp", out var expiration) &&
                expiration.ValueKind == JsonValueKind.Number)
            {
                return expiration.TryGetDouble(out var expiresAt) && double.IsFinite(expiresAt) &&
                    expiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60;
            }

            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static byte[] DecodeBase64Url(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '='));
    }
}
