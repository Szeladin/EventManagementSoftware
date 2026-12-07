using UbbEvents.Infrastructure.Time;

namespace UbbEvents.IntegrationTests.Time;

public class UniversityTimeTests
{
    private static readonly DateTime Summer = new(2027, 7, 1, 12, 0, 0);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void MissingSettingMeansPolishTime(string? zoneId)
    {
        var time = UniversityTime.Create(zoneId);

        Assert.Equal(TimeSpan.FromHours(2), time.LocalTimeZone.GetUtcOffset(Summer));
    }

    [Fact]
    public void ConfiguredZoneIsUsed()
    {
        var time = UniversityTime.Create("UTC");

        Assert.Equal(TimeSpan.Zero, time.LocalTimeZone.GetUtcOffset(Summer));
    }

    [Fact]
    public void UnknownZoneStopsTheApplication()
    {
        Assert.Throws<TimeZoneNotFoundException>(() => UniversityTime.Create("Europe/Atlantyda"));
    }
}