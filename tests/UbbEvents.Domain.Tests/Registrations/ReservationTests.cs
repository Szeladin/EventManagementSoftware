using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Tests.Registrations;

public class ReservationTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2027, 5, 20);
    private static readonly DateOnly LastDay = new(2027, 5, 22);

    private static ReservationDetails Group(int participants = 20, int guardians = 2, string? institution = "SP 5 w Bielsku-Białej") =>
        new(ReservationKind.Group, participants, guardians, institution, "ul. Szkolna 1", "klasa 6b");

    private static ReservationDetails Private(int participants = 2) => new(ReservationKind.Private, participants);

    internal static Slot Slot(int? limit = 25, ReservationKinds kinds = ReservationKinds.All, int reserved = 0)
    {
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);
        if (limit is null)
        {
            type.SetFormSections(hasSchedule: true, hasParticipantLimit: false);
        }

        var content = new OfferContent(
            MainEventId: 0,
            ActivityTypeId: 0,
            UnitId: null,
            ScienceFieldId: 2,
            TargetGroupId: 3,
            Title: "Drukowanie 3D",
            Description: "Projekt i wydruk prostego elementu.",
            DurationMinutes: 90,
            Repetitions: 1,
            MaxParticipants: limit,
            PreferredLocationId: null,
            MaterialsNote: null);
        var offer = Offer.Create("author-1", content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Now);
        offer.Submit(type, "author-1", Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", Now);

        var edition = Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        var mainEvent = edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
        var slot = Domain.Schedule.Slot.Plan(offer, mainEvent, new SlotTerm(FirstDay, new TimeOnly(10, 0), null, 4, null, kinds));
        return Reserved(slot, reserved);
    }

    internal static Slot Reserved(Slot slot, int places)
    {
        TestSetter.Property(slot, nameof(Domain.Schedule.Slot.ReservedPlaces), places);
        return slot;
    }

    [Fact]
    public void PrivateReservationTakesOnePlacePerPerson()
    {
        var reservation = Reservation.Create(User, Slot(), Private(3), Now);

        Assert.Equal(3, reservation.Places);
        Assert.Equal(0, reservation.GuardiansCount);
        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
        Assert.Equal(User, reservation.UserId);
        Assert.Null(reservation.InstitutionName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(11)]
    public void PrivateReservationIsLimitedToTenPeople(int participants)
    {
        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, Slot(), Private(participants), Now));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void PrivateReservationHasNoGuardians()
    {
        var details = new ReservationDetails(ReservationKind.Private, 2, Guardians: 1);

        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, Slot(), details, Now));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void GroupReservationCountsGuardiansTowardsLimit()
    {
        var reservation = Reservation.Create(User, Slot(), Group(20, 2), Now);

        Assert.Equal(22, reservation.Places);
        Assert.Equal("SP 5 w Bielsku-Białej", reservation.InstitutionName);
        Assert.Equal("klasa 6b", reservation.GroupDescription);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void GroupReservationRequiresInstitutionName(string? institution)
    {
        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, Slot(), Group(institution: institution), Now));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, -1)]
    [InlineData(5000, 1)]
    public void GroupReservationRejectsWrongCounts(int participants, int guardians)
    {
        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, Slot(), Group(participants, guardians), Now));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void TermWithoutLimitIsOpenAccess()
    {
        var slot = Slot(limit: null);

        Assert.False(slot.AcceptsReservations);
        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, slot, Private(), Now));
        Assert.Equal(DomainErrors.RegistrationUnavailable, ex.Code);
    }

    [Fact]
    public void TermWithoutAllowedKindsIsOpenAccess()
    {
        var slot = Slot(kinds: ReservationKinds.None);

        Assert.False(slot.AcceptsReservations);
        Assert.False(slot.Allows(ReservationKind.Group));
    }

    [Fact]
    public void ReservationKindMustBeAllowedOnTerm()
    {
        var slot = Slot(kinds: ReservationKinds.Group);

        var ex = Assert.Throws<DomainException>(() => Reservation.Create(User, slot, Private(), Now));

        Assert.Equal(DomainErrors.ReservationKindNotAllowed, ex.Code);
        Assert.Equal(22, Reservation.Create(User, slot, Group(), Now).Places);
    }

    [Fact]
    public void FreePlacesFollowReservedCounter()
    {
        Assert.Equal(25, Slot().FreePlaces);
        Assert.Equal(3, Slot(reserved: 22).FreePlaces);
        Assert.Equal(0, Slot(reserved: 25).FreePlaces);
    }

    [Fact]
    public void ChangeReturnsDifferenceInPlaces()
    {
        var reservation = Reservation.Create(User, Slot(), Group(20, 2), Now);

        Assert.Equal(5, reservation.Change(Group(25, 2)));
        Assert.Equal(-16, reservation.Change(Group(10, 1)));
        Assert.Equal(0, reservation.Change(Group(10, 1, "LO nr 2")));
        Assert.Equal("LO nr 2", reservation.InstitutionName);
    }

    [Fact]
    public void ChangeCannotSwitchKind()
    {
        var reservation = Reservation.Create(User, Slot(), Private(2), Now);

        var ex = Assert.Throws<DomainException>(() => reservation.Change(Group()));

        Assert.Equal(DomainErrors.ReservationKindNotAllowed, ex.Code);
    }

    [Fact]
    public void RejectedChangeLeavesReservationUntouched()
    {
        var reservation = Reservation.Create(User, Slot(), Group(20, 2), Now);

        Assert.Throws<DomainException>(() => reservation.Change(Group(30, 2, institution: null)));

        Assert.Equal(20, reservation.ParticipantsCount);
        Assert.Equal("SP 5 w Bielsku-Białej", reservation.InstitutionName);
    }

    [Fact]
    public void BusParkingIsKeptOnlyForGroups()
    {
        var group = Reservation.Create(User, Slot(), Group() with { NeedsBusParking = true }, Now);
        var single = Reservation.Create(User, Slot(), Private() with { NeedsBusParking = true }, Now);

        Assert.True(group.NeedsBusParking);
        Assert.False(single.NeedsBusParking);
        group.ChangeCounts(10, 1);
        Assert.True(group.NeedsBusParking);
        group.Change(Group() with { NeedsBusParking = false });
        Assert.False(group.NeedsBusParking);
    }

    [Fact]
    public void OrganizerChangesOnlyCounts()
    {
        var reservation = Reservation.Create(User, Slot(), Group(20, 2), Now);

        Assert.Equal(-7, reservation.ChangeCounts(14, 1));
        Assert.Equal("SP 5 w Bielsku-Białej", reservation.InstitutionName);
        Assert.Equal("klasa 6b", reservation.GroupDescription);
    }

    [Fact]
    public void CancellationByUserEndsReservation()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);

        reservation.Cancel(byOrganizer: false, null, Now.AddDays(1));

        Assert.Equal(ReservationStatus.CancelledByUser, reservation.Status);
        Assert.Equal(Now.AddDays(1), reservation.CancelledAt);
        Assert.False(reservation.IsActive);
    }

    [Fact]
    public void CancellationByOrganizerKeepsNote()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);

        reservation.Cancel(byOrganizer: true, "  Zajęcia odwołane z powodu choroby prowadzącego. ", Now);

        Assert.Equal(ReservationStatus.CancelledByOrganizer, reservation.Status);
        Assert.Equal("Zajęcia odwołane z powodu choroby prowadzącego.", reservation.CancellationNote);
    }

    [Fact]
    public void TooLongCancellationNoteLeavesReservationActive()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);

        var ex = Assert.Throws<DomainException>(() => reservation.Cancel(true, new string('x', Reservation.NoteMaxLength + 1), Now));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public void CancelledReservationCannotBeChangedOrCancelledAgain()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);
        reservation.Cancel(byOrganizer: false, null, Now);

        Assert.Equal(DomainErrors.ReservationNotActive, Assert.Throws<DomainException>(() => reservation.Change(Private(3))).Code);
        Assert.Equal(DomainErrors.ReservationNotActive, Assert.Throws<DomainException>(() => reservation.Cancel(true, null, Now)).Code);
    }

    [Fact]
    public void DetachedReservationHasNoOwner()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);

        reservation.Detach();

        Assert.Null(reservation.UserId);
        Assert.True(reservation.IsActive);
    }

    [Fact]
    public void ReminderIsMarkedOnceAndCanBeReset()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);
        Assert.Null(reservation.ReminderSentAt);

        reservation.MarkReminded(Now.AddDays(1));
        Assert.Equal(Now.AddDays(1), reservation.ReminderSentAt);

        reservation.ResetReminder();
        Assert.Null(reservation.ReminderSentAt);
    }

    [Fact]
    public void CancelledReservationCannotBeReminded()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);
        reservation.Cancel(byOrganizer: false, null, Now);

        var ex = Assert.Throws<DomainException>(() => reservation.MarkReminded(Now));

        Assert.Equal(DomainErrors.ReservationNotActive, ex.Code);
    }

    [Fact]
    public void DetachedReservationKeepsNoPersonalText()
    {
        var reservation = Reservation.Create(User, Slot(), Group() with { GroupDescription = "Klasa 3b, opiekun Jan Kowalski" }, Now);
        reservation.Cancel(byOrganizer: true, "Prowadzący zachorował", Now);

        reservation.Detach();

        Assert.Null(reservation.UserId);
        Assert.Null(reservation.GroupDescription);
        Assert.Null(reservation.CancellationNote);
        Assert.Equal(22, reservation.Places);
    }

    [Fact]
    public void UpcomingReservationIsCancelledWhenTheAccountIsDeleted()
    {
        var reservation = Reservation.Create(User, Slot(), Group(), Now);

        var released = reservation.ReleaseForAccountDeletion(upcoming: true, Now.AddDays(1));

        Assert.Equal(22, released);
        Assert.Equal((ReservationStatus.CancelledByUser, Now.AddDays(1)), (reservation.Status, reservation.CancelledAt));
        Assert.Null(reservation.UserId);
        Assert.Null(reservation.GroupDescription);
    }

    [Fact]
    public void PastReservationIsOnlyDetachedWhenTheAccountIsDeleted()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);

        Assert.Equal(0, reservation.ReleaseForAccountDeletion(upcoming: false, Now));
        Assert.True(reservation.IsActive);
        Assert.Null(reservation.UserId);
    }

    [Fact]
    public void CancelledReservationReleasesNothingAgain()
    {
        var reservation = Reservation.Create(User, Slot(), Private(), Now);
        reservation.Cancel(byOrganizer: true, "Prowadzący zachorował", Now);

        Assert.Equal(0, reservation.ReleaseForAccountDeletion(upcoming: true, Now.AddDays(1)));
        Assert.Equal((ReservationStatus.CancelledByOrganizer, Now), (reservation.Status, reservation.CancelledAt));
        Assert.Null(reservation.CancellationNote);
    }
}