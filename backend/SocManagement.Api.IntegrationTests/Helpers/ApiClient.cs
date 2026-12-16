using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Net.Http.Headers;
using SocManagement.Api.IntegrationTests.Fixtures;
using SocManagement.Api.IntegrationTests.TestData;

namespace SocManagement.Api.IntegrationTests.Helpers;

public sealed class ApiClient(HttpClient http, string remoteIp) : IDisposable
{
    public const string SessionCookie = "soc.session";
    public const string MfaCookie = "soc.mfa";

    public Dictionary<string, string> Cookies { get; } = [];

    public string RemoteIp => remoteIp;

    public Task<HttpResponseMessage> LoginAsync(TestAccount account) => LoginAsync(account.Email, account.Password);

    public Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        PostAsync("/api/auth/login", new { email, password });

    public Task<HttpResponseMessage> VerifyMfaAsync(string code) => PostAsync("/api/auth/mfa/verify", new { code });

    public Task<HttpResponseMessage> MeAsync() => GetAsync("/api/auth/me");

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path);

    public Task<HttpResponseMessage> PutAsync(string path, object body) => SendAsync(HttpMethod.Put, path, body);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null,
        params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(AuthApiFactory.RemoteIpHeader, remoteIp);

        if (Cookies.Count > 0)
        {
            request.Headers.Add(HeaderNames.Cookie, string.Join("; ", Cookies.Select(cookie => $"{cookie.Key}={cookie.Value}")));
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body, body.GetType());
        }

        var response = await http.SendAsync(request);

        foreach (var cookie in SetCookies(response))
        {
            var name = cookie.Name.ToString();
            if (cookie.Expires <= DateTimeOffset.UnixEpoch)
            {
                Cookies.Remove(name);
            }
            else
            {
                Cookies[name] = cookie.Value.ToString();
            }
        }

        return response;
    }

    public static IReadOnlyList<SetCookieHeaderValue> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues(HeaderNames.SetCookie, out var values)
            ? SetCookieHeaderValue.ParseList(values.ToList()).ToList()
            : [];

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    public void Dispose() => http.Dispose();
}
