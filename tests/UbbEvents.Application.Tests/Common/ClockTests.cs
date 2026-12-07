using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;

namespace UbbEvents.Application.Tests.Common;

public class ClockTests
{
    private static readonly TimeZoneInfo Warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    private static FakeTimeProvider At(DateTimeOffset utc)
    {
        var time = new FakeTimeProvider(utc);
        time.SetLocalTimeZone(Warsaw);
        return time;
    }

    [Fact]
    public void TodayIsTheUniversityDayNotTheServerDay()
    {
        var time = At(new DateTimeOffset(2027, 5, 19, 22, 30, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2027, 5, 20), time.Today());
        Assert.Equal(new DateTime(2027, 5, 20, 0, 30, 0), time.LocalNow());
    }

    [Fact]
    public void LocalDayFollowsWinterOffset()
    {
        var time = At(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2027, 1, 16), time.LocalDay(new DateTimeOffset(2027, 1, 15, 23, 30, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2027, 1, 15), time.LocalDay(new DateTimeOffset(2027, 1, 15, 22, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void StartOfDayHasTheOffsetOfThatDay()
    {
        var time = At(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.Equal(new DateTimeOffset(2027, 5, 20, 0, 0, 0, TimeSpan.FromHours(2)), time.StartOfDay(new DateOnly(2027, 5, 20)));
        Assert.Equal(new DateTimeOffset(2027, 1, 20, 0, 0, 0, TimeSpan.FromHours(1)), time.StartOfDay(new DateOnly(2027, 1, 20)));
    }

    [Fact]
    public void AdvancingTheClockMovesToday()
    {
        var time = At(new DateTimeOffset(2027, 5, 19, 21, 0, 0, TimeSpan.Zero));
        Assert.Equal(new DateOnly(2027, 5, 19), time.Today());

        time.Advance(TimeSpan.FromHours(2));

        Assert.Equal(new DateOnly(2027, 5, 20), time.Today());
    }
}