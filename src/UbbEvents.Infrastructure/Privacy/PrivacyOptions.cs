namespace UbbEvents.Infrastructure.Privacy;

public sealed class PrivacyOptions
{
    public const string SectionName = "Privacy";

    public bool Enabled { get; set; } = true;

    public int IntervalMinutes { get; set; } = 60;

    public bool IsValid() => IntervalMinutes > 0;
}