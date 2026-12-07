using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Tests.Schedule;

public class SlotConflictsTests
{
    private const string Anna = "anna.nowak@example.com";
    private const string Jan = "jan.kowalski@example.com";
    private static readonly DateOnly Day = new(2027, 5, 20);

    private static PlannedSlot Planned(
        int id, int offerId, int locationId, int startHour, int endHour, DateOnly? date = null, params string[] leaders) =>
        new(id, offerId, locationId, date ?? Day, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0), leaders);

    [Fact]
    public void SameRoomAtOverlappingTimeConflicts()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 2, locationId: 4, 11, 13, leaders: Jan)]);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(SlotConflictKind.Location, conflict.Kind);
        Assert.Equal(7, conflict.Other.SlotId);
    }

    [Fact]
    public void AdjacentSlotsInSameRoomDoNotConflict()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 11, leaders: Anna),
            [Planned(7, 2, locationId: 4, 11, 12, leaders: Anna), Planned(8, 2, locationId: 4, 9, 10, leaders: Anna)]);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void SameRoomOnAnotherDayDoesNotConflict()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 2, locationId: 4, 10, 12, Day.AddDays(1), Anna)]);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void SameLeaderInAnotherRoomConflicts()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: [Anna, Jan]),
            [Planned(7, 2, locationId: 9, 11, 13, leaders: "JAN.KOWALSKI@example.com")]);

        var conflict = Assert.Single(conflicts);
        Assert.Equal(SlotConflictKind.Leader, conflict.Kind);
        Assert.Equal(Jan, conflict.LeaderEmail);
    }

    [Fact]
    public void SameRoomAndSameLeaderGiveTwoConflicts()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 2, locationId: 4, 11, 13, leaders: Anna)]);

        Assert.Equal([SlotConflictKind.Location, SlotConflictKind.Leader], conflicts.Select(c => c.Kind));
    }

    [Fact]
    public void OtherTermsOfSameOfferConflictThroughLeader()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 1, locationId: 9, 10, 12, leaders: Anna)]);

        Assert.Equal(SlotConflictKind.Leader, Assert.Single(conflicts).Kind);
    }

    [Fact]
    public void EditedSlotDoesNotConflictWithItself()
    {
        var conflicts = SlotConflicts.Find(
            Planned(7, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 1, locationId: 4, 10, 12, leaders: Anna)]);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void DifferentLeadersInDifferentRoomsDoNotConflict()
    {
        var conflicts = SlotConflicts.Find(
            Planned(0, 1, locationId: 4, 10, 12, leaders: Anna),
            [Planned(7, 2, locationId: 9, 10, 12, leaders: Jan)]);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void ScopedRolePlansOnlyInAssignedMainEvents()
    {
        var role = RoleAccess.Create("Koordynator", false, true, [Permissions.PlanSchedule]);

        var access = ScheduleAccess.From([role], true, [CoordinatorScope.ForMainEvent("u1", 10), CoordinatorScope.ForUnit("u1", 1, 20)]);

        Assert.True(access.Covers(10));
        Assert.False(access.Covers(11));
    }

    [Fact]
    public void RoleWithoutScopePlansEverywhere()
    {
        var role = RoleAccess.Create("Koordynator główny", false, false, [Permissions.PlanSchedule]);

        Assert.True(ScheduleAccess.From([role], true, []).Covers(11));
    }

    [Fact]
    public void PlanningNeedsItsOwnPermission()
    {
        var role = RoleAccess.Create("Koordynator główny", false, false, [Permissions.DecideOffers]);

        var access = ScheduleAccess.From([role], true, [CoordinatorScope.ForMainEvent("u1", 10)]);

        Assert.False(access.HasAny);
        Assert.False(access.Covers(10));
    }

    [Fact]
    public void PlanningRoleRequiringTwoFactorNeedsConfirmedSession()
    {
        var role = RoleAccess.Create("Koordynator główny", true, false, [Permissions.PlanSchedule]);

        Assert.False(ScheduleAccess.From([role], false, []).Covers(10));
        Assert.True(ScheduleAccess.From([role], true, []).Covers(10));
    }

    [Fact]
    public void ReservationDeskUsesItsOwnPermission()
    {
        var planner = RoleAccess.Create("Planista", false, false, [Permissions.PlanSchedule]);
        var desk = RoleAccess.Create("Koordynator", false, true, [Permissions.ManageReservations]);
        CoordinatorScope[] scopes = [CoordinatorScope.ForMainEvent("u1", 10)];

        Assert.False(MainEventAccess.From([planner], Permissions.ManageReservations, true, scopes).HasAny);
        var access = MainEventAccess.From([desk], Permissions.ManageReservations, true, scopes);
        Assert.True(access.Covers(10));
        Assert.False(access.Covers(11));
    }

    [Fact]
    public void TermsOfOneOfferAreCheckedAgainstOthersAndEachOther()
    {
        var conflicts = SlotConflicts.FindAmong(
            [Planned(1, 5, locationId: 4, 10, 12, leaders: Anna), Planned(2, 5, locationId: 6, 11, 13, leaders: Anna)],
            [Planned(7, 9, locationId: 4, 11, 12, leaders: Jan), Planned(8, 9, locationId: 4, 14, 15, leaders: Anna)]);

        Assert.Equal(2, conflicts.Count);
        Assert.Contains(conflicts, c => c.Term.SlotId == 1 && c.Conflict.Kind == SlotConflictKind.Location && c.Conflict.Other.SlotId == 7);
        Assert.Contains(conflicts, c => c.Term.SlotId == 1 && c.Conflict.Kind == SlotConflictKind.Leader && c.Conflict.Other.SlotId == 2);
    }
}