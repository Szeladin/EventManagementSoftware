using UbbEvents.Application.Common;
using UbbEvents.Infrastructure.Time;

namespace UbbEvents.IntegrationTests.Database;

public sealed class TestClock : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly long started = System.GetTimestamp();

    private TestClock()
    {
    }

    public static TestClock Instance { get; } = new();

    public static DateTimeOffset Now => Instance.GetUtcNow();

    public static DateOnly Today => Instance.Today();

    public override TimeZoneInfo LocalTimeZone { get; } = UniversityTime.Create(null).LocalTimeZone;

    public override DateTimeOffset GetUtcNow() => Start + System.GetElapsedTime(started);
}
