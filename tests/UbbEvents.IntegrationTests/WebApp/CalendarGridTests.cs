using System.Globalization;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.IntegrationTests.WebApp;

public sealed class CalendarGridTests
{
    private static readonly DateOnly Day = new(2030, 5, 20);

    private static ProgramTerm Term(int id, string start, string end, string room = "A") =>
        new(id, id, 1, "Zajęcia", Day, TimeOnly.Parse(start, CultureInfo.InvariantCulture), TimeOnly.Parse(end, CultureInfo.InvariantCulture), room, null, 10, 0,
            ReservationKinds.All, false, false, 1, "Warsztat", null, null, null, null, null, null, null, null, null);

    [Theory]
    [InlineData("08:00", "16:00", 7, 17)]
    [InlineData("06:15", "16:30", 6, 17)]
    [InlineData("00:00", "23:30", 0, 24)]
    public void AxisHasMarginToFullHour(string start, string end, int first, int last) =>
        Assert.Equal((first, last), CalendarGrid.Hours([Term(1, start, end)]));

    [Fact]
    public void TermsTouchingEachOtherShareALane()
    {
        var lanes = CalendarGrid.Lanes([Term(2, "10:00", "11:00"), Term(1, "09:00", "10:00")]);

        Assert.Equal([1, 2], Assert.Single(lanes).Select(t => t.SlotId));
    }

    [Fact]
    public void OverlappingTermsGetSeparateLanes() =>
        Assert.Equal(2, CalendarGrid.Lanes([Term(1, "09:00", "10:30"), Term(2, "10:00", "11:00")]).Count);

    [Fact]
    public void OverlapInOneRoomKeepsBothBlocksVisible()
    {
        var columns = CalendarGrid.ByRoom(
            [Term(1, "09:00", "10:00"), Term(2, "09:30", "10:30"), Term(3, "09:00", "10:00", "B")], t => t.LocationName);

        Assert.Equal(["A", "A", "B"], columns.Select(c => c.Name));
    }

    [Fact]
    public void TogetherNamesOnlyTheFirstColumn()
    {
        var columns = CalendarGrid.Together([Term(1, "09:00", "10:00"), Term(2, "09:00", "10:00")], "Wszystkie");

        Assert.Equal(["Wszystkie", ""], columns.Select(c => c.Name));
    }

    [Fact]
    public void ShownDayPrefersChosenThenTodayThenFirst()
    {
        DateOnly[] days = [Day, Day.AddDays(1)];

        Assert.Equal(days[0], ProgramView.ShownDay(days, days[0], days[1]));
        Assert.Equal(days[1], ProgramView.ShownDay(days, null, days[1]));
        Assert.Equal(days[1], ProgramView.ShownDay(days, Day.AddDays(9), days[1]));
        Assert.Equal(days[0], ProgramView.ShownDay(days, null, Day.AddDays(9)));
    }
}