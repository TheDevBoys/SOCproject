namespace SocManagement.Api.Services;

public interface IEmailQueue
{
    void EnqueueSecurityNotification(string email, string name, SecurityNotification notification, DateTime occurredAtUtc);

    void EnqueuePasswordReset(string email, string name, string resetUrl, TimeSpan validFor);

    ValueTask<Func<IEmailService, CancellationToken, Task>> DequeueAsync(CancellationToken cancellationToken);
}

public enum SecurityNotification
{
    PasswordChanged,
    PasswordReset,
    MfaReset
}
