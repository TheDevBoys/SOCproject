using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SocManagement.Api.Services;
using SocManagement.Api.UnitTests.Helpers;

namespace SocManagement.Api.UnitTests.Services;

public class EmailServiceTests
{
    private const string Recipient = "boran.demirci@devboyzTest.com";
    private const string ApiKey = "fictional-api-key";

    [Fact]
    public async Task SendPasswordResetEmail_SendsLinkAndLifetime()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK);

        await Service(handler).SendPasswordResetEmailAsync(Recipient, "BoranTest",
            "http://localhost:3000/reset-password#token=abc", TimeSpan.FromMinutes(15));

        var (request, body) = Assert.Single(handler.Requests);
        Assert.Equal("https://api.resend.com/emails", request.RequestUri!.ToString());
        Assert.Equal($"Bearer {ApiKey}", request.Headers.Authorization!.ToString());
        var html = Html(body);
        Assert.Contains("http://localhost:3000/reset-password#token=abc", html);
        Assert.Contains("15 minutes", html);
        Assert.DoesNotContain("{{", html);
    }

    [Theory]
    [InlineData(SecurityNotification.PasswordChanged, "Your password was changed")]
    [InlineData(SecurityNotification.PasswordReset, "Your password was reset")]
    [InlineData(SecurityNotification.MfaReset, "Your multi-factor authentication was reset")]
    public async Task SendSecurityNotification_DescribesEventAndEncodesName(SecurityNotification notification, string title)
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK);

        await Service(handler).SendSecurityNotificationAsync(Recipient, "<script>x</script>", notification,
            new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));

        var body = Assert.Single(handler.Requests).Body;
        Assert.Contains(title, JsonDocument.Parse(body).RootElement.GetProperty("subject").GetString());
        Assert.DoesNotContain("<script>", Html(body));
        Assert.Contains("1 January 2026", Html(body));
    }

    [Fact]
    public async Task SendSecurityNotification_RejectsUnknownNotification() =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Service(new StubHttpMessageHandler(HttpStatusCode.OK))
            .SendSecurityNotificationAsync(Recipient, "BoranTest", (SecurityNotification)99, DateTime.UtcNow));

    [Fact]
    public async Task SendInvitationEmail_SendsInvitationLink()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK);

        await Service(handler).SendInvitationEmailAsync(Recipient, "BoranTest", "http://localhost:3000/invite?token=abc");

        Assert.Contains("http://localhost:3000/invite?token=abc", Html(Assert.Single(handler.Requests).Body));
    }

    [Fact]
    public async Task SendEmail_WithoutConfiguration_SendsNothing()
    {
        var handler = new StubHttpMessageHandler(HttpStatusCode.OK);

        await Assert.ThrowsAsync<EmailProviderException>(() =>
            Service(handler, apiKey: null).SendEmailAsync(Recipient, "Subject", "Body"));
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendEmail_WhenProviderRejects_ThrowsWithoutLeakingApiKey(HttpStatusCode statusCode)
    {
        var handler = new StubHttpMessageHandler(statusCode, $$"""{"message":"bad key {{ApiKey}}"}""");

        var exception = await Assert.ThrowsAsync<EmailProviderException>(() =>
            Service(handler).SendEmailAsync(Recipient, "Subject", "Body"));

        Assert.Contains(((int)statusCode).ToString(), exception.Message);
        Assert.DoesNotContain(ApiKey, exception.Message);
    }

    [Fact]
    public async Task SendEmail_WhenProviderReturnsInvalidJson_ThrowsProviderException() =>
        await Assert.ThrowsAsync<EmailProviderException>(() =>
            Service(new StubHttpMessageHandler(HttpStatusCode.BadGateway, "<html>")).SendEmailAsync(Recipient, "Subject", "Body"));

    private static EmailService Service(HttpMessageHandler handler, string? apiKey = ApiKey) =>
        new(new HttpClient(handler),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resend:ApiKey"] = apiKey,
                ["Resend:FromEmail"] = "noreply@devboyzTest.com"
            }).Build(),
            NullLogger<EmailService>.Instance,
            new TestWebHostEnvironment());

    private static string Html(string body) =>
        WebUtility.HtmlDecode(JsonDocument.Parse(body).RootElement.GetProperty("html").GetString()!
            .Replace("&lt;", "[").Replace("&gt;", "]"));
}
