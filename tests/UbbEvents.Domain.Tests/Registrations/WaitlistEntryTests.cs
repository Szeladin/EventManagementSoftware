using UbbEvents.Domain.Common;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class WaitlistEntryTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTime BeforeStart = new(2027, 5, 20, 9, 59, 0);

    private static ReservationDetails Group(int participants = 20, int guardians = 2) =>
        new(ReservationKind.Group, participants, guardians, " SP 5 ", null, "klasa 6b");

    [Fact]
    public void EntryKeepsNormalizedReservationData()
    {
        var entry = WaitlistEntry.Create(User, ReservationTests.Slot(25, reserved: 25), Group(), Now);

        Assert.Equal(WaitlistStatus.Waiting, entry.Status);
        Assert.Equal(22, entry.Places);
        Assert.Equal("SP 5", entry.InstitutionName);
        Assert.Equal(Now, entry.CreatedAt);
    }

    [Fact]
    public void EntryLargerThanTheTermIsRejected()
    {
        var error = Assert.Throws<DomainException>(() => WaitlistEntry.Create(User, ReservationTests.Slot(20), Group(), Now));

        Assert.Equal(DomainErrors.ValueOutOfRange, error.Code);
    }

    [Fact]
    public void EntryFollowsTermRules()
    {
        var error = Assert.Throws<DomainException>(() =>
            WaitlistEntry.Create(User, ReservationTests.Slot(25, ReservationKinds.Private), Group(), Now));

        Assert.Equal(DomainErrors.ReservationKindNotAllowed, error.Code);
    }

    [Fact]
    public void BookedEntryBecomesConfirmedReservation()
    {
        var slot = ReservationTests.Slot(25);
        var entry = WaitlistEntry.Create(User, slot, Group(), Now);

        var reservation = entry.Book(Anna(), slot, OpenEdition(), BeforeStart, Now.AddHours(1));

        Assert.Equal(WaitlistStatus.Booked, entry.Status);
        Assert.Equal(Now.AddHours(1), entry.ClosedAt);
        Assert.Equal(User, reservation.UserId);
        Assert.Equal(22, reservation.Places);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public void BookingChecksAccountAndRegistrationWindow()
    {
        var slot = ReservationTests.Slot(25);
        var entry = WaitlistEntry.Create(User, slot, Group(), Now);
        var blocked = Anna();
        blocked.Block("admin", isAdmin: false, anotherActiveAdminExists: true);

        Assert.Equal(DomainErrors.AccountBlocked,
            Assert.Throws<DomainException>(() => entry.Book(blocked, slot, OpenEdition(), BeforeStart, Now)).Code);
        Assert.Equal(DomainErrors.RegistrationUnavailable,
            Assert.Throws<DomainException>(() => entry.Book(Anna(), slot, OpenEdition(), BeforeStart.AddMinutes(1), Now)).Code);
        Assert.Throws<ArgumentException>(() =>
            entry.Book(Account.Register("inny", "Jan", "Nowak", Language.Pl, Now), slot, OpenEdition(), BeforeStart, Now));
        Assert.True(entry.IsWaiting);
    }

    [Fact]
    public void ClosedEntryCannotBeUsedAgain()
    {
        var slot = ReservationTests.Slot(25);
        var entry = WaitlistEntry.Create(User, slot, Group(), Now);
        entry.Leave(Now);

        Assert.Equal(WaitlistStatus.Left, entry.Status);
        Assert.Equal(DomainErrors.WaitlistNotActive, Assert.Throws<DomainException>(() => entry.Book(Anna(), slot, OpenEdition(), BeforeStart, Now)).Code);
        Assert.Equal(DomainErrors.WaitlistNotActive, Assert.Throws<DomainException>(() => entry.Expire(Now)).Code);
    }

    private static Account Anna() => Account.Register(User, "Anna", "Nowak", Language.Pl, Now);

    private static Edition Edition(DateOnly opensOn, DateOnly closesOn)
    {
        var edition = Domain.Editions.Edition.Create("Festiwal Nauki 2027", null, null, null, new DateOnly(2027, 5, 20), new DateOnly(2027, 5, 22));
        edition.AddMainEvent("Piknik naukowy", null, null, null, new DateOnly(2027, 5, 20), new DateOnly(2027, 5, 20));
        edition.SetTimeWindow(TimeWindowKind.Registration, opensOn, closesOn);
        edition.Publish();
        return edition;
    }

    private static Edition OpenEdition() => Edition(new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 20));

    [Theory]
    [InlineData(25, true)]
    [InlineData(10, true)]
    [InlineData(3, false)]
    [InlineData(0, false)]
    public void JoiningNeedsTooFewFreePlaces(int reserved, bool allowed)
    {
        var slot = ReservationTests.Slot(25, reserved: reserved);

        if (allowed)
        {
            var entry = WaitlistEntry.Join(Anna(), slot, OpenEdition(), Group(), BeforeStart, Now);
            Assert.Equal((User, 22, WaitlistStatus.Waiting), (entry.UserId, entry.Places, entry.Status));
        }
        else
        {
            var error = Assert.Throws<DomainException>(() => WaitlistEntry.Join(Anna(), slot, OpenEdition(), Group(), BeforeStart, Now));
            Assert.Equal(DomainErrors.PlacesAvailable, error.Code);
        }
    }

    [Fact]
    public void JoiningFollowsBookingRules()
    {
        var slot = ReservationTests.Slot(25, reserved: 25);
        var blocked = Anna();
        blocked.Block("admin", isAdmin: false, anotherActiveAdminExists: true);

        Assert.Equal(DomainErrors.AccountBlocked,
            Assert.Throws<DomainException>(() => WaitlistEntry.Join(blocked, slot, OpenEdition(), Group(), BeforeStart, Now)).Code);
        Assert.Equal(DomainErrors.RegistrationUnavailable,
            Assert.Throws<DomainException>(() => WaitlistEntry.Join(Anna(), slot, OpenEdition(), Group(), BeforeStart.AddMinutes(1), Now)).Code);
    }

    [Theory]
    [InlineData("2027-05-01", "2027-05-20", "2027-05-20 09:59", false)]
    [InlineData("2027-05-01", "2027-05-20", "2027-05-20 10:00", true)]
    [InlineData("2027-05-01", "2027-05-10", "2027-05-12 12:00", true)]
    [InlineData("2027-05-15", "2027-05-19", "2027-05-12 12:00", false)]
    public void EntryExpiresWhenBookingIsOver(string opensOn, string closesOn, string localNow, bool expired)
    {
        var edition = Edition(DateOnly.Parse(opensOn, System.Globalization.CultureInfo.InvariantCulture),
            DateOnly.Parse(closesOn, System.Globalization.CultureInfo.InvariantCulture));
        var now = DateTime.Parse(localNow, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(expired, WaitlistEntry.HasExpired(edition, ReservationTests.Slot(25, reserved: 25), now));
    }

    [Fact]
    public void EntryOfCancelledTermExpires()
    {
        var slot = ReservationTests.Slot(25, reserved: 25);
        slot.Cancel(null);

        Assert.True(WaitlistEntry.HasExpired(OpenEdition(), slot, BeforeStart));
    }

    [Fact]
    public void FirstEntryThatFitsGetsThePlaces()
    {
        var slot = ReservationTests.Slot(25, reserved: 25);
        var large = WaitlistEntry.Create(User, slot, Group(), Now);
        var left = WaitlistEntry.Create("user-2", slot, new ReservationDetails(ReservationKind.Private, 1), Now.AddMinutes(1));
        left.Leave(Now.AddMinutes(2));
        var small = WaitlistEntry.Create("user-3", slot, new ReservationDetails(ReservationKind.Private, 2), Now.AddMinutes(3));
        WaitlistEntry[] entries = [small, left, large];

        Assert.Same(large, WaitlistEntry.FirstThatFits(entries, 22));
        Assert.Same(small, WaitlistEntry.FirstThatFits(entries, 5));
        Assert.Null(WaitlistEntry.FirstThatFits(entries, 1));
    }
}