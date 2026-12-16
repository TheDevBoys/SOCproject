using System.Net;

namespace SocManagement.Api.UnitTests.Helpers;

public sealed class StubHttpMessageHandler(HttpStatusCode statusCode, string body = "{}") : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(statusCode) { Content = new StringContent(body) };
    }
}
