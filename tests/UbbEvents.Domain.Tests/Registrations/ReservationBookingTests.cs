using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class ReservationBookingTests
{
    private static readonly DateTimeOffset Now = new(2027, 5, 10, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2027, 5, 20);
    private static readonly DateTime BeforeStart = new(2027, 5, 20, 9, 59, 0);
    private static readonly TimeOnly PathStart = new(10, 0);
    private static readonly ReservationDetails Two = new(ReservationKind.Private, 2);

    private static Account Anna() => Domain.Accounts.Account.Register("user-1", "Anna", "Nowak", Language.Pl, Now);

    private static Edition OpenEdition(bool published = true, int deadlineDays = 1)
    {
        var edition = Domain.Editions.Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, new DateOnly(2027, 5, 22));
        edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, FirstDay);
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), FirstDay);
        edition.UpdateReservationSettings(deadlineDays, 1);
        if (published)
        {
            edition.Publish();
        }

        return edition;
    }

    private static Reservation Booked() => Reservation.Book(Anna(), ReservationTests.Slot(), OpenEdition(), Two, BeforeStart.AddDays(-10), Now);

    [Fact]
    public void BookingBeforeStartCreatesConfirmedReservationOfTheAccount()
    {
        var slot = ReservationTests.Slot();

        var reservation = Reservation.Book(Anna(), slot, OpenEdition(), Two, BeforeStart, Now);

        Assert.Equal(("user-1", slot.Id, 2, ReservationStatus.Confirmed), (reservation.UserId, reservation.SlotId, reservation.Places, reservation.Status));
        Assert.Equal(Now, reservation.CreatedAt);
    }

    [Fact]
    public void BlockedAccountCannotBook()
    {
        var account = Anna();
        account.Block("admin", isAdmin: false, anotherActiveAdminExists: true);

        var ex = Assert.Throws<DomainException>(() => Reservation.Book(account, ReservationTests.Slot(), OpenEdition(), Two, BeforeStart, Now));

        Assert.Equal(DomainErrors.AccountBlocked, ex.Code);
    }

    [Fact]
    public void ActivityThatAlreadyStartedCannotBeBooked()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Reservation.Book(Anna(), ReservationTests.Slot(), OpenEdition(), Two, BeforeStart.AddMinutes(1), Now));

        Assert.Equal(DomainErrors.RegistrationUnavailable, ex.Code);
    }

    [Fact]
    public void UnpublishedEditionDoesNotTakeReservations()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Reservation.Book(Anna(), ReservationTests.Slot(), OpenEdition(published: false), Two, BeforeStart, Now));

        Assert.Equal(DomainErrors.RegistrationUnavailable, ex.Code);
    }

    [Fact]
    public void ClosedWindowDoesNotTakeReservations()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Reservation.Book(Anna(), ReservationTests.Slot(), OpenEdition(), Two, new DateTime(2027, 4, 30, 12, 0, 0), Now));

        Assert.Equal(DomainErrors.RegistrationUnavailable, ex.Code);
    }

    [Fact]
    public void KindNotAllowedOnTheTermIsRejected()
    {
        var slot = ReservationTests.Slot(kinds: ReservationKinds.Group);

        var ex = Assert.Throws<DomainException>(() => Reservation.Book(Anna(), slot, OpenEdition(), Two, BeforeStart, Now));

        Assert.Equal(DomainErrors.ReservationKindNotAllowed, ex.Code);
    }

    [Theory]
    [InlineData(1, 19, true)]
    [InlineData(1, 20, false)]
    [InlineData(0, 20, true)]
    public void OwnerChangesOnlyUntilDeadline(int deadlineDays, int todayDay, bool allowed)
    {
        var reservation = Booked();
        var today = new DateTime(2027, 5, todayDay, 9, 0, 0);

        if (allowed)
        {
            Assert.Equal(3, reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 5), ReservationTests.Slot(), OpenEdition(deadlineDays: deadlineDays), today));
            Assert.Equal(5, reservation.Places);
        }
        else
        {
            var ex = Assert.Throws<DomainException>(() =>
                reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 5), ReservationTests.Slot(), OpenEdition(deadlineDays: deadlineDays), today));
            Assert.Equal(DomainErrors.ChangeDeadlinePassed, ex.Code);
            Assert.Equal(2, reservation.Places);
        }
    }

    [Fact]
    public void OwnerCancelsBeforeDeadline()
    {
        var reservation = Booked();

        reservation.CancelByOwner(ReservationTests.Slot(), 1, new DateTime(2027, 5, 19, 12, 0, 0), Now.AddDays(1));

        Assert.Equal((ReservationStatus.CancelledByUser, Now.AddDays(1)), (reservation.Status, reservation.CancelledAt));
        Assert.False(reservation.IsActive);
    }

    [Fact]
    public void OwnerCannotCancelAfterDeadline()
    {
        var reservation = Booked();

        var ex = Assert.Throws<DomainException>(() => reservation.CancelByOwner(ReservationTests.Slot(), 1, BeforeStart, Now));

        Assert.Equal(DomainErrors.ChangeDeadlinePassed, ex.Code);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public void WithZeroDaysOwnerCancelsUntilTheTermStarts()
    {
        var reservation = Booked();

        var ex = Assert.Throws<DomainException>(() => reservation.CancelByOwner(ReservationTests.Slot(), 0, BeforeStart.AddMinutes(1), Now));
        Assert.Equal(DomainErrors.ChangeDeadlinePassed, ex.Code);

        reservation.CancelByOwner(ReservationTests.Slot(), 0, BeforeStart, Now);
        Assert.False(reservation.IsActive);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    public void CancelledReservationCannotBeChangedByOwner(int todayDay)
    {
        var reservation = Booked();
        reservation.CancelByOwner(ReservationTests.Slot(), 1, new DateTime(2027, 5, 1, 12, 0, 0), Now);
        var today = new DateTime(2027, 5, todayDay, 9, 0, 0);

        var ex = Assert.Throws<DomainException>(() => reservation.CancelByOwner(ReservationTests.Slot(), 1, today, Now));

        Assert.Equal(DomainErrors.ReservationNotActive, ex.Code);
    }

    [Fact]
    public void TermOfAnotherReservationIsRejected()
    {
        var reservation = Booked();
        var other = ReservationTests.Slot();
        TestSetter.Id(other, 99);

        Assert.Throws<ArgumentException>(() => reservation.CancelByOwner(other, 1, new DateTime(2027, 5, 1, 12, 0, 0), Now));
    }

    [Fact]
    public void OutsideRegistrationTheNumberOfPeopleCanOnlyGoDown()
    {
        var edition = OpenEdition();
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 10));
        var afterWindow = new DateTime(2027, 5, 11, 9, 0, 0);
        var slot = ReservationTests.Slot();
        var path = PublishedPath();
        var onTerm = Booked();
        var onPath = Reservation.Book(Anna(), path, PathStart, OpenEdition(), Two, BeforeStart.AddDays(-10), Now);
        var three = new ReservationDetails(ReservationKind.Private, 3);

        Assert.Equal(DomainErrors.RegistrationUnavailable,
            Assert.Throws<DomainException>(() => onTerm.ChangeByOwner(three, slot, edition, afterWindow)).Code);
        Assert.Equal(DomainErrors.RegistrationUnavailable,
            Assert.Throws<DomainException>(() => onPath.ChangeByOwner(three, path, PathStart, edition, afterWindow)).Code);
        Assert.Equal((2, 2), (onTerm.Places, onPath.Places));

        Assert.Equal(0, onTerm.ChangeByOwner(Two, slot, edition, afterWindow));
        Assert.Equal(-1, onTerm.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 1), slot, edition, afterWindow));
        Assert.Equal(-1, onPath.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 1), path, PathStart, edition, afterWindow));
        Assert.Equal(2, onTerm.ChangeByOwner(three, slot, edition, new DateTime(2027, 5, 10, 9, 0, 0)));
    }

    [Fact]
    public void GuardiansCountWhenGrowingOutsideRegistration()
    {
        var edition = OpenEdition();
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 10));
        var afterWindow = new DateTime(2027, 5, 11, 9, 0, 0);
        var slot = ReservationTests.Slot();
        var group = Reservation.Book(
            Anna(), slot, OpenEdition(), new ReservationDetails(ReservationKind.Group, 10, 1, "SP 5", null, "klasa 6b"), BeforeStart.AddDays(-10), Now);

        Assert.Equal(DomainErrors.RegistrationUnavailable, Assert.Throws<DomainException>(() =>
            group.ChangeByOwner(new ReservationDetails(ReservationKind.Group, 10, 2, "SP 5", null, "klasa 6b"), slot, edition, afterWindow)).Code);
        Assert.Equal(0, group.ChangeByOwner(new ReservationDetails(ReservationKind.Group, 9, 2, "SP 5", null, "klasa 6b"), slot, edition, afterWindow));
    }

    [Fact]
    public void ReservationOnCancelledTermCannotBeChangedButCanBeCancelled()
    {
        var reservation = Booked();
        var slot = ReservationTests.Slot();
        slot.Cancel(null);

        var ex = Assert.Throws<DomainException>(() =>
            reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 3), slot, OpenEdition(), new DateTime(2027, 5, 1, 12, 0, 0)));
        Assert.Equal(DomainErrors.SlotCancelled, ex.Code);
        Assert.Equal(2, reservation.Places);

        reservation.CancelByOwner(slot, 1, new DateTime(2027, 5, 1, 12, 0, 0), Now);
        Assert.Equal(ReservationStatus.CancelledByUser, reservation.Status);
    }

    private static EducationPath PublishedPath()
    {
        var edition = OpenEdition();
        var details = new PathDetails("Ścieżka", null, null, null, FirstDay, "Hol", null, PathMode.Limited, 20, ReservationKinds.All);
        var path = EducationPath.Create(edition.MainEvents.First(), details,
            [new PathTerm(0, 0, FirstDay, PathStart, new TimeOnly(11, 0), 25, 0, false)]);
        path.Publish();
        return path;
    }

    [Fact]
    public void PathIsBookedUntilItsFirstActivityStarts()
    {
        var path = PublishedPath();

        var reservation = Reservation.Book(Anna(), path, PathStart, OpenEdition(), Two, BeforeStart, Now);
        Assert.Equal(("user-1", path.Id, (int?)null, 2), (reservation.UserId, reservation.PathId!.Value, reservation.SlotId, reservation.Places));

        Assert.Equal(DomainErrors.RegistrationUnavailable,
            Assert.Throws<DomainException>(() => Reservation.Book(Anna(), path, PathStart, OpenEdition(), Two, BeforeStart.AddMinutes(1), Now)).Code);
        var blocked = Anna();
        blocked.Block("admin", isAdmin: false, anotherActiveAdminExists: true);
        Assert.Equal(DomainErrors.AccountBlocked,
            Assert.Throws<DomainException>(() => Reservation.Book(blocked, path, PathStart, OpenEdition(), Two, BeforeStart, Now)).Code);
    }

    [Fact]
    public void PathReservationChangesUntilDeadlineAndNotAfterCancellation()
    {
        var path = PublishedPath();
        var reservation = Reservation.Book(Anna(), path, PathStart, OpenEdition(), Two, BeforeStart.AddDays(-10), Now);

        Assert.Equal(1, reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 3), path, PathStart, OpenEdition(), new DateTime(2027, 5, 19, 12, 0, 0)));
        Assert.Equal(DomainErrors.ChangeDeadlinePassed, Assert.Throws<DomainException>(() =>
            reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 4), path, PathStart, OpenEdition(), BeforeStart)).Code);
        Assert.Equal(DomainErrors.ChangeDeadlinePassed, Assert.Throws<DomainException>(() =>
            reservation.ChangeByOwner(new ReservationDetails(ReservationKind.Private, 4), path, PathStart, OpenEdition(deadlineDays: 0), BeforeStart.AddMinutes(1))).Code);

        path.Cancel(null);
        Assert.Equal(DomainErrors.PathCancelled, Assert.Throws<DomainException>(() =>
            reservation.CancelByOwner(path, PathStart, 1, new DateTime(2027, 5, 1, 12, 0, 0), Now)).Code);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public void ReservationOfAnotherPathIsRejected()
    {
        var path = PublishedPath();
        var reservation = Reservation.Book(Anna(), path, PathStart, OpenEdition(), Two, BeforeStart.AddDays(-10), Now);
        var other = PublishedPath();
        TestSetter.Id(other, 99);

        Assert.Throws<ArgumentException>(() => reservation.CancelByOwner(other, PathStart, 1, new DateTime(2027, 5, 1, 12, 0, 0), Now));
        Assert.Throws<ArgumentException>(() => reservation.ChangeByOwner(Two, other, PathStart, OpenEdition(), new DateTime(2027, 5, 1, 12, 0, 0)));
    }
}