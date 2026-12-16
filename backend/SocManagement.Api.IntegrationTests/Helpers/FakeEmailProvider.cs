using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SocManagement.Api.IntegrationTests.Helpers;

public sealed class FakeEmailProvider : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public IReadOnlyList<SentEmail> To(string address) => _sent.Where(email => email.To == address).ToList();

    public async Task WaitForAsync(string address, int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (To(address).Count < count)
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var payload = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        _sent.Enqueue(new SentEmail(
            payload.RootElement.GetProperty("to")[0].GetString()!,
            payload.RootElement.GetProperty("subject").GetString()!,
            WebUtility.HtmlDecode(payload.RootElement.GetProperty("html").GetString()!)));
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}

public sealed record SentEmail(string To, string Subject, string Html)
{
    public string ResetToken() => Regex.Match(Html, "/reset-password#token=([A-Za-z0-9_-]+)").Groups[1].Value;
}
