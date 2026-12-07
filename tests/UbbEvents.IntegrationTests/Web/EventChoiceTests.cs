using UbbEvents.Application.Schedule;
using UbbEvents.Web.Formatting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class EventChoiceTests
{
    private static ScheduleEventOption Event(int id, string name, string edition) => new(id, name, null, edition, null, default, default);

    [Fact]
    public void EventsAreGroupedByEditionInTheirOrder()
    {
        var events = new[] { Event(3, "Noc", "Nowa"), Event(2, "Piknik", "Nowa"), Event(1, "Piknik", "Stara") };

        Assert.Equal([("Nowa", "3,2"), ("Stara", "1")], events.ByEdition().Select(g => (g.Key, string.Join(',', g.Select(e => e.Id)))));
        Assert.Equal("Stara", events.EditionOf(1));
        Assert.Null(events.EditionOf(null));
        Assert.Null(events.EditionOf(9));
    }
}
