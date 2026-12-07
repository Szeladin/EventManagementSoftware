namespace UbbEvents.Domain.Notifications;

public sealed class OutgoingEmail
{
    public const int MaxErrorLength = 2000;
    public const int SubjectMaxLength = 300;

    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromMinutes(60),
    ];

    private OutgoingEmail()
    {
    }

    public long Id { get; private set; }
    public string To { get; private set; } = string.Empty;
    public string? ToName { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string HtmlBody { get; private set; } = string.Empty;
    public string TextBody { get; private set; } = string.Empty;

    public EmailStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    private static string SingleLine(string subject)
    {
        var line = subject.ReplaceLineEndings(" ").Trim();
        if (line.Length <= SubjectMaxLength)
        {
            return line;
        }

        var cut = SubjectMaxLength - 1;
        if (char.IsHighSurrogate(line[cut - 1]))
        {
            cut--;
        }

        return line[..cut] + "…";
    }

    public static OutgoingEmail Create(
        string to, string? toName, string subject, string htmlBody, string textBody, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        return new OutgoingEmail
        {
            To = to.Trim(),
            ToName = string.IsNullOrWhiteSpace(toName) ? null : toName.Trim(),
            Subject = SingleLine(subject),
            HtmlBody = htmlBody ?? string.Empty,
            TextBody = textBody ?? string.Empty,
            Status = EmailStatus.Pending,
            CreatedAt = now,
            NextAttemptAt = now,
        };
    }

    public void MarkSent(DateTimeOffset now)
    {
        Status = EmailStatus.Sent;
        SentAt = now;
        LastError = null;
    }

    public void NoteServerUnavailable(string error) => LastError = Truncate(error);

    public void MarkAttemptFailed(string error, DateTimeOffset now, int maxAttempts)
    {
        Attempts++;
        LastError = Truncate(error);

        if (Attempts >= maxAttempts)
        {
            Status = EmailStatus.Failed;
            return;
        }

        var delay = RetryDelays[Math.Min(Attempts, RetryDelays.Length) - 1];
        NextAttemptAt = now + delay;
    }

    private static string Truncate(string error) =>
        string.IsNullOrEmpty(error) || error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
}