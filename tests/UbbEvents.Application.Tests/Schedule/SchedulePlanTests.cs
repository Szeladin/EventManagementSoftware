using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Schedule;

public sealed class SchedulePlanTests
{
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly ScheduleEventOption Event = new(1, "Piknik", null, "Edycja", null, Day, Day.AddDays(2));

    private static SlotItem Slot(int id) => new(
        id, Day, new TimeOnly(9, 0), new TimeOnly(10, 0), 5, "Sala", null, 20, 30, 0, ReservationKinds.All, SlotStatus.Active, null, 0, []);

    private static SchedulePlan Plan(params SlotItem[] slots) => new(
        1, "Zajęcia", OfferStatus.Accepted, new NamedOption(1, "Edycja", null), Event, null, null, 60, 2, 20, null, [], 2, slots, []);

    [Fact]
    public void ReservationsDoNotChangeTheTerms()
    {
        var plan = Plan(Slot(1), Slot(2));

        Assert.True(plan.SameTermsAs(Plan(Slot(1), Slot(2) with { ReservedPlaces = 4, Reservations = 2, Paths = ["Ścieżka"] })));
    }

    [Fact]
    public void EveryVisibleChangeOfTermsIsNoticed()
    {
        var plan = Plan(Slot(1));
        SlotItem[] changed =
        [
            Slot(2), Slot(1) with { Date = Day.AddDays(1) }, Slot(1) with { StartTime = new TimeOnly(8, 0) },
            Slot(1) with { EndTime = new TimeOnly(11, 0) }, Slot(1) with { LocationId = 6 }, Slot(1) with { Capacity = 10 },
            Slot(1) with { AllowedKinds = ReservationKinds.Group }, Slot(1) with { Status = SlotStatus.Cancelled },
        ];

        Assert.All(changed, slot => Assert.False(plan.SameTermsAs(Plan(slot))));
        Assert.False(plan.SameTermsAs(Plan(Slot(1), Slot(2))));
        Assert.False(plan.SameTermsAs(plan with { Status = OfferStatus.Scheduled }));
        Assert.False(plan.SameTermsAs(null));
    }

    [Fact]
    public void NewTermDateIsNeitherBeforeTheEventNorInThePast()
    {
        var plan = Plan(Slot(1) with { Date = Day.AddDays(1) }, Slot(2) with { Date = Day.AddDays(2), Status = SlotStatus.Cancelled });

        Assert.Equal((Day, Day.AddDays(1)), (plan.FirstDay(Day.AddDays(-5)), plan.SuggestedDate(Day.AddDays(-5))));
        Assert.Equal((Day.AddDays(2), Day.AddDays(2)), (plan.FirstDay(Day.AddDays(2)), plan.SuggestedDate(Day.AddDays(2))));
        Assert.Equal(Day.AddDays(1), plan.SuggestedDate(Day.AddDays(1)));
        Assert.Equal((Day, Day.AddDays(1)), (Plan().SuggestedDate(Day.AddDays(-1)), Plan().SuggestedDate(Day.AddDays(1))));
    }

    [Fact]
    public void OnlyTermWithoutHistoryReservationsAndPathsCanBeRemoved()
    {
        Assert.True(Slot(1).CanRemove);
        Assert.False((Slot(1) with { HasHistory = true }).CanRemove);
        Assert.False((Slot(1) with { ReservedPlaces = 2 }).CanRemove);
        Assert.False((Slot(1) with { Paths = ["Ścieżka"] }).CanRemove);
    }
}
