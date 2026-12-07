using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Tests.Schedule;

public class SlotTests
{
    private const string Author = "author-1";
    private const string Coordinator = "coordinator-1";
    private const int Room = 4;
    private static readonly DateTimeOffset Now = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2027, 5, 20);
    private static readonly DateOnly LastDay = new(2027, 5, 22);
    private static readonly OfferLeaderData Leader = new(null, "Anna", "Nowak", "anna.nowak@example.com");

    private static ActivityType Workshop() =>
        (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);

    private static ActivityType Stand()
    {
        var type = Workshop();
        type.SetFormSections(hasSchedule: false, hasParticipantLimit: false);
        return type;
    }

    private static MainEvent Event()
    {
        var edition = Edition.Create("Festiwal Nauki 2027", null, null, null, FirstDay, LastDay);
        return edition.AddMainEvent("Piknik naukowy", null, null, null, FirstDay, LastDay);
    }

    private static Offer Accepted(ActivityType? type = null, int? repetitions = 2)
    {
        type ??= Workshop();
        var content = new OfferContent(
            MainEventId: 0,
            ActivityTypeId: 0,
            UnitId: null,
            ScienceFieldId: 2,
            TargetGroupId: 3,
            Title: "Drukowanie 3D",
            Description: "Projekt i wydruk prostego elementu.",
            DurationMinutes: 90,
            Repetitions: repetitions,
            MaxParticipants: 25,
            PreferredLocationId: null,
            MaterialsNote: null);
        var offer = Offer.Create(Author, content, type, [Leader], [], Now);
        offer.Submit(type, Author, Now);
        offer.Decide(OfferDecision.Accept, null, Coordinator, Now);
        return offer;
    }

    private static SlotTerm Term(DateOnly? date = null, int hour = 10, TimeOnly? end = null, int? capacity = null) =>
        new(date ?? FirstDay, new TimeOnly(hour, 0), end, Room, capacity);

    private static Slot Reserved(Slot slot, int places)
    {
        TestSetter.Property(slot, nameof(Slot.ReservedPlaces), places);
        return slot;
    }

    [Fact]
    public void EndTimeFollowsOfferDuration()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());

        Assert.Equal(new TimeOnly(10, 0), slot.StartTime);
        Assert.Equal(new TimeOnly(11, 30), slot.EndTime);
        Assert.Equal(FirstDay, slot.Date);
        Assert.Equal(Room, slot.LocationId);
    }

    [Fact]
    public void GivenEndTimeIsIgnoredWhenOfferHasDuration()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term(end: new TimeOnly(18, 0)));

        Assert.Equal(new TimeOnly(11, 30), slot.EndTime);
    }

    [Fact]
    public void CapacityDefaultsToOfferLimit()
    {
        Assert.Equal(25, Slot.Plan(Accepted(), Event(), Term()).Capacity);
        Assert.Equal(12, Slot.Plan(Accepted(), Event(), Term(capacity: 12)).Capacity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(5001)]
    public void CapacityOutOfRangeIsRejected(int capacity)
    {
        var ex = Assert.Throws<DomainException>(() => Slot.Plan(Accepted(), Event(), Term(capacity: capacity)));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void DateOutsideMainEventIsRejected()
    {
        var ex = Assert.Throws<DomainException>(() => Slot.Plan(Accepted(), Event(), Term(date: LastDay.AddDays(1))));

        Assert.Equal(DomainErrors.SlotOutsideEvent, ex.Code);
    }

    [Fact]
    public void SlotCannotCrossMidnight()
    {
        var ex = Assert.Throws<DomainException>(() => Slot.Plan(Accepted(), Event(), Term(hour: 23)));

        Assert.Equal(DomainErrors.SlotTimeRange, ex.Code);
    }

    [Fact]
    public void OfferWithoutDurationNeedsEndTime()
    {
        var offer = Accepted(Stand());

        var ex = Assert.Throws<DomainException>(() => Slot.Plan(offer, Event(), Term()));

        Assert.Equal(DomainErrors.SlotEndRequired, ex.Code);
    }

    [Fact]
    public void OfferWithoutDurationUsesGivenEndTimeAndHasNoLimit()
    {
        var slot = Slot.Plan(Accepted(Stand()), Event(), Term(hour: 9, end: new TimeOnly(15, 0)));

        Assert.Equal(new TimeOnly(15, 0), slot.EndTime);
        Assert.Null(slot.Capacity);
    }

    [Fact]
    public void EndTimeBeforeStartIsRejected()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Slot.Plan(Accepted(Stand()), Event(), Term(hour: 9, end: new TimeOnly(9, 0))));

        Assert.Equal(DomainErrors.SlotTimeRange, ex.Code);
    }

    [Fact]
    public void OnlyAcceptedOrScheduledOfferCanBePlanned()
    {
        var type = Workshop();
        var offer = Offer.Create(Author, new OfferContent(0, 0, null, 2, 3, "Tytuł", "Opis", 90, 2, 25, null, null), type, [Leader], [], Now);
        offer.Submit(type, Author, Now);

        var ex = Assert.Throws<DomainException>(() => Slot.Plan(offer, Event(), Term()));

        Assert.Equal(DomainErrors.OfferNotPlannable, ex.Code);
    }

    [Fact]
    public void ChangeMovesSlotAndRecomputesEnd()
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Slot.Plan(offer, mainEvent, Term());

        slot.Change(offer, mainEvent, new SlotTerm(LastDay, new TimeOnly(14, 0), null, 9, 10));

        Assert.Equal(LastDay, slot.Date);
        Assert.Equal(new TimeOnly(15, 30), slot.EndTime);
        Assert.Equal(9, slot.LocationId);
        Assert.Equal(10, slot.Capacity);
    }

    [Theory]
    [InlineData(25, 30, false)]
    [InlineData(30, 30, false)]
    [InlineData(31, 30, true)]
    [InlineData(31, null, false)]
    public void RoomCapacityIsExceededOnlyByLargerLimit(int limit, int? roomCapacity, bool exceeded)
    {
        var slot = Slot.Plan(Accepted(), Event(), Term(capacity: limit));

        Assert.Equal(exceeded, slot.ExceedsCapacityOf(roomCapacity));
    }

    [Fact]
    public void SlotWithoutLimitNeverExceedsRoom()
    {
        var slot = Slot.Plan(Accepted(Stand()), Event(), Term(hour: 9, end: new TimeOnly(15, 0)));

        Assert.False(slot.ExceedsCapacityOf(1));
    }

    [Fact]
    public void RequiredSlotsFollowRepetitions()
    {
        Assert.Equal(2, Accepted().RequiredSlots);
        Assert.Equal(1, Accepted(Stand(), repetitions: null).RequiredSlots);
    }

    [Fact]
    public void MarkScheduledPublishesAcceptedOffer()
    {
        var offer = Accepted();

        offer.MarkScheduled(Coordinator, Now.AddDays(1));

        Assert.Equal(OfferStatus.Scheduled, offer.Status);
        Assert.True(offer.IsPlannable);
        Assert.Equal(OfferHistoryAction.Scheduled, offer.History.Last().Action);
    }

    [Fact]
    public void MarkScheduledTwiceIsRejected()
    {
        var offer = Accepted();
        offer.MarkScheduled(Coordinator, Now);

        var ex = Assert.Throws<DomainException>(() => offer.MarkScheduled(Coordinator, Now));

        Assert.Equal(DomainErrors.OfferNotPlannable, ex.Code);
    }

    [Fact]
    public void MarkUnscheduledReturnsOfferToPlanning()
    {
        var offer = Accepted();
        offer.MarkScheduled(Coordinator, Now);

        offer.MarkUnscheduled(Coordinator, Now.AddHours(1));

        Assert.Equal(OfferStatus.Accepted, offer.Status);
        Assert.Equal(OfferHistoryAction.Unscheduled, offer.History.Last().Action);
    }

    [Fact]
    public void ScheduledOfferCanStillBeWithdrawn()
    {
        var offer = Accepted();
        offer.MarkScheduled(Coordinator, Now);

        offer.Cancel(Author, Now.AddDays(1));

        Assert.Equal(OfferStatus.Cancelled, offer.Status);
        Assert.False(offer.IsPlannable);
    }

    [Fact]
    public void NewTermAllowsBothReservationKinds()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());

        Assert.Equal(ReservationKinds.All, slot.AllowedKinds);
        Assert.True(slot.AcceptsReservations);
        Assert.Equal(0, slot.ReservedPlaces);
    }

    [Fact]
    public void TermWithReservationsCanMoveAndKeepsItsPlaces()
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Reserved(Slot.Plan(offer, mainEvent, Term()), 10);

        slot.Change(offer, mainEvent, new SlotTerm(LastDay, new TimeOnly(12, 0), null, Room + 1, null));

        Assert.Equal(LastDay, slot.Date);
        Assert.Equal(new TimeOnly(12, 0), slot.StartTime);
        Assert.Equal(Room + 1, slot.LocationId);
        Assert.Equal(10, slot.ReservedPlaces);
    }

    [Fact]
    public void TermLimitCannotDropBelowReservedPlaces()
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Reserved(Slot.Plan(offer, mainEvent, Term()), 10);

        var ex = Assert.Throws<DomainException>(() => slot.Change(offer, mainEvent, Term(capacity: 9)));

        Assert.Equal(DomainErrors.CapacityBelowReserved, ex.Code);
        Assert.Equal(25, slot.Capacity);
    }

    [Theory]
    [InlineData(ReservationKinds.Private, ReservationKinds.None, false)]
    [InlineData(ReservationKinds.Private, ReservationKinds.Group, false)]
    [InlineData(ReservationKinds.All, ReservationKinds.Private, false)]
    [InlineData(ReservationKinds.Private, ReservationKinds.Private, true)]
    [InlineData(ReservationKinds.Group, ReservationKinds.All, true)]
    [InlineData(ReservationKinds.None, ReservationKinds.None, true)]
    public void KindWithReservationsCannotBeTurnedOff(ReservationKinds reserved, ReservationKinds kinds, bool allowed)
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Slot.Plan(offer, mainEvent, Term(capacity: 10));
        void Change() => slot.Change(offer, mainEvent, new SlotTerm(FirstDay, new TimeOnly(10, 0), null, Room, 10, kinds), reserved);

        if (allowed)
        {
            Change();
            Assert.Equal(kinds, slot.AllowedKinds);
        }
        else
        {
            Assert.Equal(DomainErrors.KindHasReservations, Assert.Throws<DomainException>(Change).Code);
            Assert.Equal(ReservationKinds.All, slot.AllowedKinds);
        }
    }

    [Fact]
    public void LimitCannotBeRemovedFromTermWithReservations()
    {
        var offer = Accepted(Stand());
        var mainEvent = Event();
        var empty = Slot.Plan(offer, mainEvent, Term(hour: 9, end: new TimeOnly(15, 0), capacity: 10));
        var taken = Reserved(Slot.Plan(offer, mainEvent, Term(hour: 9, end: new TimeOnly(15, 0), capacity: 10)), 2);

        empty.Change(offer, mainEvent, Term(hour: 9, end: new TimeOnly(15, 0)));
        var ex = Assert.Throws<DomainException>(() => taken.Change(offer, mainEvent, Term(hour: 9, end: new TimeOnly(15, 0))));

        Assert.Null(empty.Capacity);
        Assert.Equal(DomainErrors.LimitHasReservations, ex.Code);
        Assert.Equal((10, 2), (taken.Capacity, taken.ReservedPlaces));
    }

    [Fact]
    public void TermWithReservationsKeepsLimitAndKindsEditable()
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Reserved(Slot.Plan(offer, mainEvent, Term()), 10);

        slot.Change(offer, mainEvent, new SlotTerm(FirstDay, new TimeOnly(10, 0), null, Room, 10, ReservationKinds.Group));

        Assert.Equal(10, slot.Capacity);
        Assert.Equal(0, slot.FreePlaces);
        Assert.False(slot.Allows(ReservationKind.Private));
    }

    [Fact]
    public void TermWithReservationsCannotBeRemoved()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());
        slot.EnsureRemovable(hasHistory: false);

        Reserved(slot, 1);

        Assert.Equal(DomainErrors.SlotHasReservations, Assert.Throws<DomainException>(() => slot.EnsureRemovable(hasHistory: false)).Code);
    }

    [Fact]
    public void UnknownReservationKindsAreRejected()
    {
        var term = new SlotTerm(FirstDay, new TimeOnly(10, 0), null, Room, null, (ReservationKinds)8);

        var ex = Assert.Throws<DomainException>(() => Slot.Plan(Accepted(), Event(), term));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void CancelledTermKeepsMessageAndStopsReservations()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());

        slot.Cancel("  Prowadzący zachorował. ");

        Assert.True(slot.IsCancelled);
        Assert.Equal("Prowadzący zachorował.", slot.CancellationMessage);
        Assert.False(slot.AcceptsReservations);
        Assert.False(slot.Allows(ReservationKind.Group));
    }

    [Fact]
    public void CancelledTermHoldsNoPlaces()
    {
        var slot = Reserved(Slot.Plan(Accepted(), Event(), Term(capacity: 10)), 4);

        slot.Cancel(null);

        Assert.Equal(0, slot.ReservedPlaces);
        slot.EnsureRemovable(hasHistory: false);
    }

    [Fact]
    public void TermWithHistoryStaysInThePlan()
    {
        var slot = Reserved(Slot.Plan(Accepted(), Event(), Term(capacity: 10)), 4);
        slot.Cancel(null);

        Assert.Equal(DomainErrors.SlotHasHistory, Assert.Throws<DomainException>(() => slot.EnsureRemovable(hasHistory: true)).Code);
    }

    [Fact]
    public void NewDurationMovesOnlyTheEndAndKeepsTheLimit()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term(capacity: 10));

        slot.ApplyDuration(120);

        Assert.Equal((new TimeOnly(10, 0), new TimeOnly(12, 0), (int?)10), (slot.StartTime, slot.EndTime, slot.Capacity));
    }

    [Fact]
    public void NewDurationCannotPassMidnight()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term(hour: 22, capacity: 10));
        var end = slot.EndTime;

        var ex = Assert.Throws<DomainException>(() => slot.ApplyDuration(180));

        Assert.Equal((DomainErrors.SlotTimeRange, end), (ex.Code, slot.EndTime));
    }

    [Fact]
    public void RecountCannotExceedTheLimit()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term(capacity: 10));

        slot.RecountPlaces(10);
        var ex = Assert.Throws<DomainException>(() => slot.RecountPlaces(11));

        Assert.Equal(DomainErrors.CapacityBelowReserved, ex.Code);
        Assert.Equal(10, slot.ReservedPlaces);
    }

    [Fact]
    public void CancelledTermCannotBeChangedOrCancelledAgain()
    {
        var offer = Accepted();
        var mainEvent = Event();
        var slot = Slot.Plan(offer, mainEvent, Term());
        slot.Cancel(null);

        Assert.Equal(DomainErrors.SlotCancelled, Assert.Throws<DomainException>(() => slot.Change(offer, mainEvent, Term(hour: 12))).Code);
        Assert.Equal(DomainErrors.SlotCancelled, Assert.Throws<DomainException>(() => slot.Cancel(null)).Code);
    }

    [Fact]
    public void CancelledFutureTermCanBeRestored()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());
        slot.Cancel("Odwołane.");

        slot.Restore(slot.Date);

        Assert.False(slot.IsCancelled);
        Assert.Null(slot.CancellationMessage);
        Assert.Equal(DomainErrors.SlotNotCancelled, Assert.Throws<DomainException>(() => slot.Restore(slot.Date)).Code);
    }

    [Fact]
    public void PastCancelledTermCannotBeRestored()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());
        slot.Cancel(null);

        Assert.Equal(DomainErrors.RestorePast, Assert.Throws<DomainException>(() => slot.Restore(slot.Date.AddDays(1))).Code);
        Assert.True(slot.IsCancelled);
    }

    [Fact]
    public void ScheduledOfferCompletesWithoutAuthor()
    {
        var offer = Accepted();
        offer.MarkScheduled(Coordinator, Now.AddDays(1));

        offer.MarkCompleted(Now.AddDays(30));

        Assert.Equal(OfferStatus.Completed, offer.Status);
        Assert.Equal(OfferHistoryAction.Completed, offer.History.Last().Action);
        Assert.Null(offer.History.Last().UserId);
        Assert.Equal(DomainErrors.OfferNotPlannable, Assert.Throws<DomainException>(() => offer.MarkCompleted(Now.AddDays(31))).Code);
    }

    [Fact]
    public void TooLongCancellationMessageLeavesTermActive()
    {
        var slot = Slot.Plan(Accepted(), Event(), Term());

        var ex = Assert.Throws<DomainException>(() => slot.Cancel(new string('x', Slot.CancellationMessageMaxLength + 1)));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
        Assert.False(slot.IsCancelled);
    }
}