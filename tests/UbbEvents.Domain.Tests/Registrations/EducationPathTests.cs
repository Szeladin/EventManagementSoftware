using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class EducationPathTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2027, 5, 20);
    private static readonly DateOnly LastDay = new(2027, 5, 22);

    private static MainEvent Event()
    {
        var edition = Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        return edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
    }

    private static PathDetails Details(
        string name = "Ścieżka młodego inżyniera", DateOnly? date = null, PathMode mode = PathMode.Exclusive, int? capacity = null,
        ReservationKinds kinds = ReservationKinds.Group) =>
        new(name, "Young engineer path", "Trzy zajęcia jednego dnia.", null, date ?? FirstDay, "Hol budynku L", new TimeOnly(8, 45),
            mode, capacity, kinds);

    private static PathTerm Term(
        int id, int fromHour, int toHour, int? capacity = 25, int reserved = 0, bool cancelled = false, DateOnly? date = null,
        int mainEventId = 0) =>
        new(id, mainEventId, date ?? FirstDay, new TimeOnly(fromHour, 0), new TimeOnly(toHour, 0), capacity, reserved, cancelled);

    private static EducationPath Path(PathMode mode = PathMode.Exclusive, int? capacity = null, int reserved = 0, bool published = true)
    {
        var path = EducationPath.Create(Event(), Details(mode: mode, capacity: capacity), [Term(1, 9, 10), Term(2, 10, 11)]);
        if (published)
        {
            path.Publish();
        }

        return Reserved(path, reserved);
    }

    private static EducationPath Reserved(EducationPath path, int places)
    {
        TestSetter.Property(path, nameof(EducationPath.ReservedPlaces), places);
        return path;
    }

    private static string Code(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void NewPathIsDraftForGroups()
    {
        var path = EducationPath.Create(Event(), Details(), [Term(2, 10, 11), Term(1, 9, 10)]);

        Assert.False(path.IsPublished);
        Assert.Equal(ReservationKinds.Group, path.AllowedKinds);
        Assert.Equal([1, 2], path.Slots.Select(s => s.SlotId));
        Assert.Equal("Hol budynku L", path.MeetingPoint);
        Assert.False(path.AcceptsReservations);
    }

    [Fact]
    public void PathDayMustFallWithinMainEvent()
    {
        Assert.Equal(DomainErrors.PathOutsideEvent, Code(() => EducationPath.Create(Event(), Details(date: LastDay.AddDays(1)), [])));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(5001)]
    public void LimitedPathRequiresCapacity(int? capacity)
    {
        Assert.Equal(
            DomainErrors.PathCapacityRequired,
            Code(() => EducationPath.Create(Event(), Details(mode: PathMode.Limited, capacity: capacity), [])));
    }

    [Fact]
    public void ExclusivePathHasNoOwnLimit()
    {
        var path = EducationPath.Create(Event(), Details(mode: PathMode.Exclusive, capacity: 40), []);

        Assert.Null(path.Capacity);
        Assert.Null(path.OwnFreePlaces);
    }

    [Fact]
    public void TermsMustBelongToPathDayAndEvent()
    {
        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => EducationPath.Create(Event(), Details(), [Term(1, 9, 10, date: LastDay)])));
        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => EducationPath.Create(Event(), Details(), [Term(1, 9, 10, mainEventId: 99)])));
    }

    [Fact]
    public void OverlappingTermsAreRejected()
    {
        Assert.Equal(DomainErrors.PathSlotsOverlap, Code(() => EducationPath.Create(Event(), Details(), [Term(1, 9, 11), Term(2, 10, 12)])));
    }

    [Fact]
    public void TermsMayFollowEachOtherDirectly()
    {
        var path = EducationPath.Create(Event(), Details(), [Term(1, 9, 10), Term(2, 10, 11), Term(3, 12, 13)]);

        Assert.Equal(3, path.Slots.Count);
    }

    [Fact]
    public void CancelledOrRepeatedTermCannotBeAdded()
    {
        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => EducationPath.Create(Event(), Details(), [Term(1, 9, 10, cancelled: true)])));
        Assert.Equal(DomainErrors.ValueOutOfRange, Code(() => EducationPath.Create(Event(), Details(), [Term(1, 9, 10), Term(1, 9, 10)])));
    }

    [Fact]
    public void PathNeedsTermsToBePublished()
    {
        var path = EducationPath.Create(Event(), Details(), []);

        Assert.Equal(DomainErrors.PathEmpty, Code(path.Publish));
    }

    [Fact]
    public void PathLeftWithoutTermsReturnsToDraft()
    {
        var mainEvent = Event();
        var path = EducationPath.Create(mainEvent, Details(), [Term(1, 9, 10)]);
        path.Publish();

        path.Update(mainEvent, Details(), []);

        Assert.False(path.IsPublished);
    }

    [Fact]
    public void DayAndTermsChangeTogether()
    {
        var mainEvent = Event();
        var path = EducationPath.Create(mainEvent, Details(), [Term(1, 9, 10)]);

        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => path.Update(mainEvent, Details(date: LastDay), [Term(1, 9, 10)])));
        path.Update(mainEvent, Details(date: LastDay), [Term(5, 9, 10, date: LastDay)]);

        Assert.Equal(LastDay, path.Date);
        Assert.Equal([5], path.Slots.Select(s => s.SlotId));
    }

    [Fact]
    public void ReservedPathKeepsDayModeAndTerms()
    {
        var mainEvent = Event();
        var path = Path(PathMode.Limited, 60, reserved: 20);
        PathTerm[] terms = [Term(1, 9, 10), Term(2, 10, 11)];

        Assert.Equal(DomainErrors.PathHasReservations, Code(() => path.Update(mainEvent, Details(mode: PathMode.Limited, capacity: 60, date: LastDay), terms)));
        Assert.Equal(DomainErrors.PathHasReservations, Code(() => path.Update(mainEvent, Details(mode: PathMode.Exclusive), terms)));
        Assert.Equal(DomainErrors.PathHasReservations, Code(() => path.Update(mainEvent, Details(mode: PathMode.Limited, capacity: 60), [Term(1, 9, 10)])));
        Assert.Equal(DomainErrors.CapacityBelowReserved, Code(() => path.Update(mainEvent, Details(mode: PathMode.Limited, capacity: 19), terms)));
        Assert.Equal(DomainErrors.PathHasReservations, Code(path.Unpublish));
        Assert.Equal(DomainErrors.PathHasReservations, Code(path.EnsureRemovable));
    }

    [Theory]
    [InlineData(ReservationKinds.Group, ReservationKinds.Private, false)]
    [InlineData(ReservationKinds.Group, ReservationKinds.None, false)]
    [InlineData(ReservationKinds.All, ReservationKinds.Group, false)]
    [InlineData(ReservationKinds.Group, ReservationKinds.All, true)]
    [InlineData(ReservationKinds.None, ReservationKinds.Private, true)]
    public void KindWithReservationsStaysOnThePath(ReservationKinds reserved, ReservationKinds kinds, bool allowed)
    {
        var mainEvent = Event();
        var path = Path(reserved: 20);
        PathTerm[] terms = [Term(1, 9, 10), Term(2, 10, 11)];
        void Update() => path.Update(mainEvent, Details(kinds: kinds), terms, reserved);

        if (allowed)
        {
            Update();
            Assert.Equal(kinds, path.AllowedKinds);
        }
        else
        {
            Assert.Equal(DomainErrors.KindHasReservations, Code(Update));
            Assert.Equal(ReservationKinds.Group, path.AllowedKinds);
        }
    }

    [Fact]
    public void ReservedPathAllowsDescriptiveChangesAndHigherLimit()
    {
        var mainEvent = Event();
        var path = Path(PathMode.Limited, 60, reserved: 20);

        path.Update(mainEvent, Details("Ścieżka inżyniera", mode: PathMode.Limited, capacity: 80, kinds: ReservationKinds.All),
            [Term(1, 9, 10), Term(2, 10, 11)]);

        Assert.Equal("Ścieżka inżyniera", path.NamePl);
        Assert.Equal(80, path.Capacity);
        Assert.True(path.Allows(ReservationKind.Private));
        Assert.True(path.IsPublished);
    }

    [Fact]
    public void ReservedPathToleratesTermCancelledLater()
    {
        var mainEvent = Event();
        var path = Path(PathMode.Limited, 60, reserved: 20);

        path.Update(mainEvent, Details("Nowa nazwa", mode: PathMode.Limited, capacity: 60), [Term(1, 9, 10, cancelled: true), Term(2, 10, 11)]);

        Assert.Equal("Nowa nazwa", path.NamePl);
    }

    [Fact]
    public void RejectedUpdateLeavesPathUntouched()
    {
        var mainEvent = Event();
        var path = Path();

        Assert.Throws<DomainException>(() => path.Update(mainEvent, Details("Inna nazwa"), [Term(1, 9, 11), Term(2, 10, 12)]));

        Assert.Equal("Ścieżka młodego inżyniera", path.NamePl);
        Assert.Equal([1, 2], path.Slots.Select(s => s.SlotId));
    }

    [Fact]
    public void CancelledPathKeepsMessageAndRejectsChanges()
    {
        var mainEvent = Event();
        var path = Path();

        path.Cancel(" Za mało zgłoszeń. ");

        Assert.Equal(PathStatus.Cancelled, path.Status);
        Assert.Equal("Za mało zgłoszeń.", path.CancellationMessage);
        Assert.False(path.AcceptsReservations);
        Assert.Equal(DomainErrors.PathCancelled, Code(() => path.Update(mainEvent, Details(), [])));
        Assert.Equal(DomainErrors.PathCancelled, Code(() => path.Cancel(null)));
    }

    [Fact]
    public void CancelledPathRestoresEmptyWhenTermsAreActive()
    {
        var path = Reserved(Path(PathMode.Limited, 60), 20);
        path.Cancel("Odwołana.");

        Assert.Equal(DomainErrors.PathRestoreTerms, Code(() => path.Restore(path.Date, termsActive: false)));
        Assert.Equal(DomainErrors.RestorePast, Code(() => path.Restore(path.Date.AddDays(1), termsActive: true)));
        path.Restore(path.Date, termsActive: true);

        Assert.True(path.IsActive);
        Assert.Equal(0, path.ReservedPlaces);
        Assert.Null(path.CancellationMessage);
        Assert.Equal(DomainErrors.PathNotCancelled, Code(() => path.Restore(path.Date, termsActive: true)));
    }

    [Fact]
    public void MovedTermMustStillFitThePath()
    {
        var path = Path();

        path.EnsureFits([Term(1, 8, 9), Term(2, 10, 11)]);
        Assert.Equal(DomainErrors.PathSlotsOverlap, Code(() => path.EnsureFits([Term(1, 10, 11), Term(2, 10, 11)])));
        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => path.EnsureFits([Term(1, 9, 10, date: LastDay), Term(2, 10, 11)])));
        path.EnsureFits([Term(1, 10, 11, cancelled: true), Term(2, 10, 11)]);
    }

    [Fact]
    public void PathReservationNeedsPublishedPathAndAllowedKind()
    {
        var group = new ReservationDetails(ReservationKind.Group, 20, 2, "SP 5");
        var single = new ReservationDetails(ReservationKind.Private, 2);

        Assert.Equal(DomainErrors.RegistrationUnavailable, Code(() => Reservation.Create(User, Path(published: false), group, Now)));
        Assert.Equal(DomainErrors.ReservationKindNotAllowed, Code(() => Reservation.Create(User, Path(), single, Now)));

        var reservation = Reservation.Create(User, Path(), group, Now);

        Assert.Equal(22, reservation.Places);
        Assert.Null(reservation.SlotId);
        Assert.NotNull(reservation.PathId);
    }

    [Fact]
    public void FreePlacesAreTheSmallestOfPathAndItsTerms()
    {
        var limited = Path(PathMode.Limited, 60, reserved: 20);

        Assert.Equal(40, PathAvailability.FreePlaces(limited, [Term(1, 9, 10, 100), Term(2, 10, 11, null)]));
        Assert.Equal(5, PathAvailability.FreePlaces(limited, [Term(1, 9, 10, 25, reserved: 20), Term(2, 10, 11, 30)]));
        Assert.Equal(0, PathAvailability.FreePlaces(limited, [Term(1, 9, 10, 25, reserved: 25)]));
    }

    [Fact]
    public void ExclusivePathIsLimitedOnlyByItsTermsUntilTaken()
    {
        Assert.Equal(25, PathAvailability.FreePlaces(Path(), [Term(1, 9, 10), Term(2, 10, 11, 30)]));
        Assert.Null(PathAvailability.FreePlaces(Path(), [Term(1, 9, 10, null)]));
        Assert.Equal(0, PathAvailability.FreePlaces(Path(reserved: 22), [Term(1, 9, 10)]));
    }

    [Fact]
    public void CancelledTermDoesNotLimitThePath()
    {
        var path = Path(PathMode.Limited, 60);

        Assert.Equal(60, PathAvailability.FreePlaces(path, [Term(1, 9, 10, 25, reserved: 25, cancelled: true), Term(2, 10, 11, 80)]));
    }
}