namespace UbbEvents.Application.Common;

public static class Clock
{
    public static DateOnly Today(this TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    public static DateTime LocalNow(this TimeProvider time) => time.GetLocalNow().DateTime;

    public static DateOnly LocalDay(this TimeProvider time, DateTimeOffset moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, time.LocalTimeZone).DateTime);

    public static DateTimeOffset StartOfDay(this TimeProvider time, DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local));
    }
}