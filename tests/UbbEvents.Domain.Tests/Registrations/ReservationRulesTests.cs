using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class ReservationRulesTests
{
    private static readonly DateOnly FirstDay = new(2027, 5, 20);
    private static readonly DateOnly LastDay = new(2027, 5, 22);

    private static Edition Edition(bool published = true, bool withWindow = true)
    {
        var edition = Domain.Editions.Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
        if (withWindow)
        {
            edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 19));
        }

        if (published)
        {
            edition.Publish();
        }

        return edition;
    }

    [Theory]
    [InlineData(1, 19, 23, true)]
    [InlineData(1, 20, 8, false)]
    [InlineData(0, 20, 9, true)]
    [InlineData(0, 20, 10, false)]
    [InlineData(0, 20, 15, false)]
    [InlineData(0, 21, 8, false)]
    [InlineData(3, 17, 23, true)]
    [InlineData(3, 18, 8, false)]
    public void ChangeIsAllowedUntilDeadlineBeforeTerm(int deadlineDays, int todayDay, int hour, bool expected)
    {
        var now = new DateTime(2027, 5, todayDay, hour, 0, 0);

        Assert.Equal(expected, ReservationRules.CanChange(FirstDay, new TimeOnly(10, 0), deadlineDays, now));
    }

    [Fact]
    public void WithoutStartTimeTheLastDayCountsWhole()
    {
        Assert.True(ReservationRules.CanChange(FirstDay, null, 0, new DateTime(2027, 5, 20, 23, 0, 0)));
    }

    [Theory]
    [InlineData(1, 18, 10, false)]
    [InlineData(1, 19, 10, true)]
    [InlineData(1, 20, 10, false)]
    [InlineData(3, 16, 10, false)]
    [InlineData(3, 17, 10, true)]
    [InlineData(3, 19, 10, true)]
    [InlineData(3, 19, 16, true)]
    [InlineData(3, 19, 17, false)]
    [InlineData(3, 19, 18, false)]
    [InlineData(0, 19, 10, false)]
    [InlineData(0, 20, 10, false)]
    public void ReminderIsDueFromReminderDayUntilDayBeforeTerm(int daysBefore, int todayDay, int createdDay, bool expected)
    {
        var today = new DateOnly(2027, 5, todayDay);
        var createdOn = new DateOnly(2027, 5, createdDay);

        Assert.Equal(expected, ReservationRules.ReminderDue(FirstDay, daysBefore, createdOn, today));
    }

    [Fact]
    public void LastChangeDayIsCountedBackFromTerm()
    {
        Assert.Equal(new DateOnly(2027, 5, 19), ReservationRules.LastChangeDay(FirstDay, 1));
        Assert.Equal(new DateOnly(2027, 4, 30), ReservationRules.LastChangeDay(FirstDay, 20));
    }

    [Theory]
    [InlineData(4, 30, false)]
    [InlineData(5, 1, true)]
    [InlineData(5, 19, true)]
    [InlineData(5, 20, false)]
    public void ReservingNeedsOpenRegistrationWindow(int month, int day, bool expected)
    {
        Assert.Equal(expected, ReservationRules.CanReserve(Edition(), FirstDay, new DateOnly(2027, month, day)));
    }

    [Fact]
    public void ReservingNeedsPublishedEditionWithWindow()
    {
        var today = new DateOnly(2027, 5, 10);

        Assert.False(ReservationRules.CanReserve(Edition(published: false), FirstDay, today));
        Assert.False(ReservationRules.CanReserve(Edition(withWindow: false), FirstDay, today));
    }

    [Fact]
    public void PastTermCannotBeReserved()
    {
        var edition = Domain.Editions.Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), LastDay);
        edition.Publish();

        Assert.True(ReservationRules.CanReserve(edition, FirstDay, FirstDay));
        Assert.False(ReservationRules.CanReserve(edition, FirstDay, FirstDay.AddDays(1)));
    }

    [Theory]
    [InlineData(9, 59, true)]
    [InlineData(10, 0, false)]
    [InlineData(18, 0, false)]
    public void TermThatAlreadyStartedTodayCannotBeReserved(int hour, int minute, bool expected)
    {
        var edition = Domain.Editions.Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), LastDay);
        edition.Publish();

        var now = FirstDay.ToDateTime(new TimeOnly(hour, minute));

        Assert.Equal(expected, ReservationRules.CanReserve(edition, FirstDay, new TimeOnly(10, 0), now));
        Assert.True(ReservationRules.CanReserve(edition, FirstDay.AddDays(1), new TimeOnly(8, 0), now));
    }
}