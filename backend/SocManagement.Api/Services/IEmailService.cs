namespace SocManagement.Api.Services;

public interface IEmailService
{
    Task SendEmailAsync(
        string to,
        string subject,
        string htmlBody
    );

    Task SendInvitationEmailAsync(
        string email,
        string name,
        string invitationUrl
    );

    Task SendPasswordResetEmailAsync(
        string email,
        string name,
        string resetUrl,
        TimeSpan validFor
    );

    Task SendSecurityNotificationAsync(
        string email,
        string name,
        SecurityNotification notification,
        DateTime occurredAtUtc
    );
}
