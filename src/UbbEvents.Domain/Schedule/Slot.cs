using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Schedule;

public enum SlotStatus
{
    Active = 0,
    Cancelled = 1,
}

public sealed record SlotTerm(
    DateOnly Date, TimeOnly StartTime, TimeOnly? EndTime, int LocationId, int? Capacity,
    ReservationKinds AllowedKinds = ReservationKinds.All);

public sealed class Slot
{
    public const int MaxCapacity = Offer.MaxParticipantsLimit;
    public const int CancellationMessageMaxLength = 1000;

    private Slot()
    {
    }

    public int Id { get; private set; }
    public int OfferId { get; private set; }
    public int LocationId { get; private set; }
    public DateOnly Date { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public int? Capacity { get; private set; }
    public int ReservedPlaces { get; private set; }
    public ReservationKinds AllowedKinds { get; private set; } = ReservationKinds.All;
    public SlotStatus Status { get; private set; }
    public string? CancellationMessage { get; private set; }

    public bool IsCancelled => Status == SlotStatus.Cancelled;

    public bool AcceptsReservations => TakesReservations(IsCancelled, Capacity, AllowedKinds);

    public int FreePlaces => FreePlacesOf(Capacity, ReservedPlaces);

    public static bool TakesReservations(bool isCancelled, int? capacity, ReservationKinds kinds) =>
        !isCancelled && capacity is not null && kinds != ReservationKinds.None;

    public static int FreePlacesOf(int? capacity, int reservedPlaces) =>
        capacity is int limit ? Math.Max(0, limit - reservedPlaces) : 0;

    public bool Allows(ReservationKind kind) => AcceptsReservations && AllowedKinds.Includes(kind);

    public static Slot Plan(Offer offer, MainEvent mainEvent, SlotTerm term)
    {
        if (!offer.IsPlannable)
        {
            throw new DomainException(DomainErrors.OfferNotPlannable);
        }

        var slot = new Slot { OfferId = offer.Id };
        slot.Change(offer, mainEvent, term);
        return slot;
    }

    public void Change(Offer offer, MainEvent mainEvent, SlotTerm term, ReservationKinds reserved = ReservationKinds.None)
    {
        if (!offer.IsPlannable || offer.Id != OfferId || offer.MainEventId != mainEvent.Id)
        {
            throw new DomainException(DomainErrors.OfferNotPlannable);
        }

        if (IsCancelled)
        {
            throw new DomainException(DomainErrors.SlotCancelled);
        }

        if (term.Date < mainEvent.StartDate || term.Date > mainEvent.EndDate)
        {
            throw new DomainException(DomainErrors.SlotOutsideEvent);
        }

        var end = ResolveEnd(offer, term);
        if (term.Capacity is < 1 or > MaxCapacity || (term.AllowedKinds & ~ReservationKinds.All) != 0)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        var capacity = term.Capacity ?? offer.MaxParticipants;
        if (capacity is int limit && limit < ReservedPlaces)
        {
            throw new DomainException(DomainErrors.CapacityBelowReserved);
        }

        if (capacity is null && ReservedPlaces > 0)
        {
            throw new DomainException(DomainErrors.LimitHasReservations);
        }

        if (!term.AllowedKinds.Covers(reserved))
        {
            throw new DomainException(DomainErrors.KindHasReservations);
        }

        Date = term.Date;
        StartTime = term.StartTime;
        EndTime = end;
        LocationId = term.LocationId;
        Capacity = capacity;
        AllowedKinds = term.AllowedKinds;
    }

    public static string? NormalizeMessage(string? message) => Text.Optional(message, CancellationMessageMaxLength);

    public void EnsureRemovable(bool hasHistory)
    {
        if (ReservedPlaces > 0)
        {
            throw new DomainException(DomainErrors.SlotHasReservations);
        }

        if (hasHistory)
        {
            throw new DomainException(DomainErrors.SlotHasHistory);
        }
    }

    public void ApplyDuration(int? minutes)
    {
        if (minutes is not int value)
        {
            return;
        }

        EndTime = EndOf(StartTime, value) ?? throw new DomainException(DomainErrors.SlotTimeRange);
    }

    public static TimeOnly? EndOf(TimeOnly start, int minutes)
    {
        var end = start.AddMinutes(minutes, out var wrappedDays);
        return wrappedDays == 0 ? end : null;
    }

    public static bool CanTakePlaceOn(DateOnly date, DateOnly today) => date >= today;

    public void RecountPlaces(int held)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(held);
        if (Capacity is int limit && held > limit)
        {
            throw new DomainException(DomainErrors.CapacityBelowReserved);
        }

        ReservedPlaces = held;
    }

    public bool ExceedsCapacityOf(int? roomCapacity) => Capacity is int limit && roomCapacity is int room && limit > room;

    public void Cancel(string? message)
    {
        if (IsCancelled)
        {
            throw new DomainException(DomainErrors.SlotCancelled);
        }

        var text = NormalizeMessage(message);
        Status = SlotStatus.Cancelled;
        CancellationMessage = text;
        ReservedPlaces = 0;
    }

    public void Restore(DateOnly today)
    {
        if (!IsCancelled)
        {
            throw new DomainException(DomainErrors.SlotNotCancelled);
        }

        if (!CanTakePlaceOn(Date, today))
        {
            throw new DomainException(DomainErrors.RestorePast);
        }

        Status = SlotStatus.Active;
        CancellationMessage = null;
    }

    private static TimeOnly ResolveEnd(Offer offer, SlotTerm term)
    {
        if (offer.DurationMinutes is int minutes)
        {
            return EndOf(term.StartTime, minutes) ?? throw new DomainException(DomainErrors.SlotTimeRange);
        }

        if (term.EndTime is not TimeOnly given)
        {
            throw new DomainException(DomainErrors.SlotEndRequired);
        }

        return given > term.StartTime ? given : throw new DomainException(DomainErrors.SlotTimeRange);
    }
}