using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SocManagement.Api.Services;

namespace SocManagement.Api.UnitTests.Services;

public class EmailQueueTests
{
    [Fact]
    public async Task Dispatch_ContinuesAfterFailedDelivery()
    {
        var queue = new EmailQueue(NullLogger<EmailQueue>.Instance);
        var service = new RecordingEmailService();
        await using var provider = new ServiceCollection().AddScoped<IEmailService>(_ => service).BuildServiceProvider();
        using var dispatcher = new EmailDispatchService(queue, provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<EmailDispatchService>.Instance);

        queue.EnqueuePasswordReset("fails@devboyzTest.com", "Fails", "http://localhost", TimeSpan.FromMinutes(15));
        queue.EnqueueSecurityNotification("works@devboyzTest.com", "Works", SecurityNotification.PasswordReset, DateTime.UtcNow);
        await dispatcher.StartAsync(CancellationToken.None);

        Assert.Equal("works@devboyzTest.com", await service.Delivered.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        await dispatcher.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Enqueue_WhenFull_DropsWithoutBlockingOrThrowing()
    {
        var queue = new EmailQueue(NullLogger<EmailQueue>.Instance);

        for (var i = 0; i < 1001; i++)
        {
            queue.EnqueueSecurityNotification("a@devboyzTest.com", "A", SecurityNotification.PasswordReset, DateTime.UtcNow);
        }

        for (var i = 0; i < 1000; i++)
        {
            await queue.DequeueAsync(CancellationToken.None);
        }

        Assert.False(queue.DequeueAsync(CancellationToken.None).IsCompleted);
    }

    private sealed class RecordingEmailService : IEmailService
    {
        public TaskCompletionSource<string> Delivered { get; } = new();

        public Task SendEmailAsync(string to, string subject, string htmlBody) => throw new NotSupportedException();

        public Task SendInvitationEmailAsync(string email, string name, string invitationUrl) => throw new NotSupportedException();

        public Task SendPasswordResetEmailAsync(string email, string name, string resetUrl, TimeSpan validFor) =>
            throw new InvalidOperationException();

        public Task SendSecurityNotificationAsync(string email, string name, SecurityNotification notification, DateTime occurredAtUtc)
        {
            Delivered.TrySetResult(email);
            return Task.CompletedTask;
        }
    }
}
