namespace UbbEvents.Infrastructure.Time;

public sealed class UniversityTime(TimeZoneInfo zone) : TimeProvider
{
    public const string DefaultZone = "Europe/Warsaw";

    public override TimeZoneInfo LocalTimeZone => zone;

    public static UniversityTime Create(string? zoneId) =>
        new(TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(zoneId) ? DefaultZone : zoneId));
}