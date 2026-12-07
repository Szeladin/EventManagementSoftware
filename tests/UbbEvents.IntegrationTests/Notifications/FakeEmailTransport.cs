using UbbEvents.Application.Notifications;

namespace UbbEvents.IntegrationTests.Notifications;

public sealed class FakeEmailTransport : IEmailTransport
{
    public List<EmailMessage> Sent { get; } = [];

    public int Calls { get; private set; }

    public Func<Exception>? Failure { get; set; }

    public Func<EmailMessage, Task>? Sending { get; set; }

    public bool IsConfigured => true;

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        Calls++;
        if (Failure is not null)
        {
            throw Failure();
        }

        if (Sending is not null)
        {
            await Sending(message);
        }

        Sent.Add(message);
    }
}