namespace UbbEvents.Application.Notifications;

public interface IEmailTransport
{
    bool IsConfigured { get; }

    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}