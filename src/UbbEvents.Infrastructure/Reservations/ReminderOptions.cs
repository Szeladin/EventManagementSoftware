namespace UbbEvents.Infrastructure.Reservations;

public sealed class ReminderOptions
{
    public const string SectionName = "Reminders";

    public int IntervalMinutes { get; set; } = 15;
    public int FirstHour { get; set; } = 7;
    public int LastHour { get; set; } = 20;
    public int BatchSize { get; set; } = 50;

    public bool IsValid() =>
        IntervalMinutes > 0
        && FirstHour is >= 0 and < 24
        && LastHour is > 0 and <= 24
        && FirstHour < LastHour
        && BatchSize > 0;

    public bool IsSendingHour(int hour) => hour >= FirstHour && hour < LastHour;
}