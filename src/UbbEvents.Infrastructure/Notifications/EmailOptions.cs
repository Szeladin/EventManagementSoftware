namespace UbbEvents.Infrastructure.Notifications;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Wydarzenia UBB";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;

    public string Security { get; set; } = "StartTls";

    public string? UserName { get; set; }
    public string? Password { get; set; }

    public int ConnectTimeoutSeconds { get; set; } = 15;
    public int BatchSize { get; set; } = 20;
    public int DelayBetweenMessagesMs { get; set; } = 1000;
    public int PollIntervalSeconds { get; set; } = 10;
    public int ServerUnavailablePauseSeconds { get; set; } = 60;
    public int MaxAttempts { get; set; } = 5;
    public int KeepSentDays { get; set; } = 7;
    public int KeepFailedDays { get; set; } = 30;

    public bool IsValid() =>
        Port is > 0 and <= 65535
        && SmtpEmailTransport.IsValidSecurity(Security)
        && ConnectTimeoutSeconds > 0
        && BatchSize > 0
        && DelayBetweenMessagesMs >= 0
        && PollIntervalSeconds > 0
        && ServerUnavailablePauseSeconds > 0
        && MaxAttempts > 0
        && KeepSentDays > 0
        && KeepFailedDays > 0;
}