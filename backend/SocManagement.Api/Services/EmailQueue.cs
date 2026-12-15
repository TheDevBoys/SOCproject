using System.Threading.Channels;

namespace SocManagement.Api.Services;

public class EmailQueue : IEmailQueue
{
    private const int Capacity = 1000;

    private readonly Channel<Func<IEmailService, CancellationToken, Task>> _channel =
        Channel.CreateBounded<Func<IEmailService, CancellationToken, Task>>(new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });

    private readonly ILogger<EmailQueue> _logger;

    public EmailQueue(ILogger<EmailQueue> logger)
    {
        _logger = logger;
    }

    public void EnqueueSecurityNotification(string email, string name, SecurityNotification notification, DateTime occurredAtUtc) =>
        Enqueue((service, _) => service.SendSecurityNotificationAsync(email, name, notification, occurredAtUtc), "security notification");

    public void EnqueuePasswordReset(string email, string name, string resetUrl, TimeSpan validFor) =>
        Enqueue((service, _) => service.SendPasswordResetEmailAsync(email, name, resetUrl, validFor), "password reset");

    public ValueTask<Func<IEmailService, CancellationToken, Task>> DequeueAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAsync(cancellationToken);

    private void Enqueue(Func<IEmailService, CancellationToken, Task> send, string kind)
    {
        if (!_channel.Writer.TryWrite(send))
        {
            _logger.LogWarning("The email queue is full; a {Kind} email was not queued.", kind);
        }
    }
}
