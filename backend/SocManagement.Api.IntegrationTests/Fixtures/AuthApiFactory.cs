using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SocManagement.Api.IntegrationTests.Helpers;
using SocManagement.Api.Services;

namespace SocManagement.Api.IntegrationTests.Fixtures;

public sealed class AuthApiFactory(string connectionString, Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    public const string FrontendOrigin = "http://localhost:3000";
    public const string RemoteIpHeader = "X-Test-Remote-Ip";

    private int _clients;

    public ManualTimeProvider Clock { get; } = new();

    public FakeEmailProvider Emails { get; } = new();

    public ApiClient CreateApiClient(string? remoteIp = null) =>
        new(CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        }), remoteIp ?? $"198.51.100.{Interlocked.Increment(ref _clients)}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Program.cs leest de CORS-origins al vóór Build(); UseSetting is dan al zichtbaar,
        // ConfigureAppConfiguration hieronder nog niet.
        builder.UseSetting("Cors:AllowedOrigins:0", FrontendOrigin);
        builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SocDb"] = connectionString,
            ["Frontend:BaseUrl"] = FrontendOrigin,
            ["PasswordReset:TokenLifetimeMinutes"] = "15",
            ["Resend:ApiKey"] = "fictional-api-key",
            ["Resend:FromEmail"] = "noreply@devboyzTest.com",
            ["NetlifyProxy:SigningSecret"] = "",
            ["NetlifyProxy:RequireSignature"] = "false",
            ["Retention:AutomaticCleanupEnabled"] = "false",
            ["Logging:LogLevel:Default"] = "Critical"
        }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter, RemoteIpStartupFilter>();
            services.AddHttpClient<IEmailService, EmailService>()
                .ConfigurePrimaryHttpMessageHandler(() => Emails);
            configureServices?.Invoke(services);
        });
    }

    private sealed class RemoteIpStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, continuation) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[RemoteIpHeader], out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                }

                return continuation(context);
            });
            next(app);
        };
    }
}
