using UbbEvents.Application.Schedule;

namespace UbbEvents.Application.Tests.Schedule;

public sealed class CurrentEventTests
{
    private static readonly DateOnly Today = new(2030, 5, 20);

    private static ScheduleEventOption Event(int id, int startsIn, int lasts = 1) =>
        new(id, "Wydarzenie", null, "Edycja", null, Today.AddDays(startsIn), Today.AddDays(startsIn + lasts - 1));

    [Fact]
    public void ChosenEventIsKeptWhenItIsOnTheList()
    {
        ScheduleEventOption[] events = [Event(1, 30), Event(2, 0)];

        Assert.Equal(1, CurrentEvent.Pick(events, 1, Today)!.Id);
        Assert.Equal(2, CurrentEvent.Pick(events, 9, Today)!.Id);
    }

    [Fact]
    public void OngoingEventComesBeforeTheNextOne()
    {
        Assert.Equal(3, CurrentEvent.Pick([Event(1, 30), Event(2, 5), Event(3, -2, lasts: 3), Event(4, -10)], null, Today)!.Id);
        Assert.Equal(2, CurrentEvent.Pick([Event(1, 30), Event(2, 5), Event(4, -10)], null, Today)!.Id);
    }

    [Fact]
    public void WhenEveryEventIsOverTheFirstOneIsShown()
    {
        Assert.Equal(7, CurrentEvent.Pick([Event(7, -3), Event(8, -40)], null, Today)!.Id);
        Assert.Null(CurrentEvent.Pick([], null, Today));
    }

    [Fact]
    public void DayIsTodayDuringTheEventAndItsFirstDayOtherwise()
    {
        var ongoing = Event(1, -2, lasts: 5);
        var next = Event(2, 3, lasts: 2);

        Assert.Equal(Today, CurrentEvent.Day(ongoing, Today));
        Assert.Equal(ongoing.EndDate, CurrentEvent.Day(ongoing, ongoing.EndDate));
        Assert.Equal(ongoing.StartDate, CurrentEvent.Day(ongoing, ongoing.EndDate.AddDays(1)));
        Assert.Equal(next.StartDate, CurrentEvent.Day(next, Today));
    }
}
