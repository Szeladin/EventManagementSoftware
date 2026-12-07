using UbbEvents.Application.Offers;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public enum SchedulePlanState
{
    ToPlan = 0,
    Planned = 1,
    All = 2,
}

public sealed record ScheduleListFilter(
    string? Search = null, int? MainEventId = null, SchedulePlanState State = SchedulePlanState.ToPlan);

public sealed record ScheduleEventOption(
    int Id, string NamePl, string? NameEn, string EditionNamePl, string? EditionNameEn, DateOnly StartDate, DateOnly EndDate);

public sealed record ScheduleOfferItem(
    int Id,
    string Title,
    OfferStatus Status,
    string MainEventNamePl,
    string? MainEventNameEn,
    string? UnitNamePl,
    string? UnitNameEn,
    string? ActivityTypeNamePl,
    string? ActivityTypeNameEn,
    int? DurationMinutes,
    int RequiredSlots,
    int PlannedSlots);

public sealed record ScheduleOfferPage(IReadOnlyList<ScheduleOfferItem> Items, int Total);

public sealed record PlanLocation(int Id, string Name, string? BuildingName, int? EditionId, int? Capacity);

public sealed record SlotItem(
    int Id,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int LocationId,
    string LocationName,
    string? BuildingName,
    int? Capacity,
    int? RoomCapacity,
    int ReservedPlaces,
    ReservationKinds AllowedKinds,
    SlotStatus Status,
    string? CancellationMessage,
    int Reservations,
    IReadOnlyList<string> Paths,
    bool HasHistory = false)
{
    public bool IsCancelled => Status == SlotStatus.Cancelled;

    public bool CanRestore { get; init; }

    public bool CanRemove => ReservedPlaces == 0 && !HasHistory && Paths.Count == 0;

    public string Version => VersionOf(Date, StartTime, EndTime, LocationId, Capacity, AllowedKinds, Status);

    public static string VersionOf(Slot slot) => VersionOf(
        slot.Date, slot.StartTime, slot.EndTime, slot.LocationId, slot.Capacity, slot.AllowedKinds, slot.Status);

    private static string VersionOf(
        DateOnly date, TimeOnly start, TimeOnly end, int locationId, int? capacity, ReservationKinds kinds, SlotStatus status) =>
        string.Join('|', date.DayNumber, start.Ticks, end.Ticks, locationId, capacity, (int)kinds, (int)status);
}

public sealed record SchedulePlan(
    int OfferId,
    string Title,
    OfferStatus Status,
    NamedOption Edition,
    ScheduleEventOption MainEvent,
    NamedOption? ActivityType,
    NamedOption? Unit,
    int? DurationMinutes,
    int? Repetitions,
    int? MaxParticipants,
    PlanLocation? PreferredLocation,
    IReadOnlyList<string> Leaders,
    int RequiredSlots,
    IReadOnlyList<SlotItem> Slots,
    IReadOnlyList<PlanLocation> Locations)
{
    public int ActiveSlots => Slots.Count(s => !s.IsCancelled);

    public bool SameTermsAs(SchedulePlan? other) =>
        other is not null
        && Status == other.Status
        && Slots.Select(s => (s.Id, s.Version)).SequenceEqual(other.Slots.Select(s => (s.Id, s.Version)));

    public int MissingSlots => Math.Max(0, RequiredSlots - ActiveSlots);

    public bool IsComplete => MissingSlots == 0;

    public bool CanFinish => Status == OfferStatus.Accepted && ActiveSlots > 0 && !IsComplete;

    public TimeOnly? EndOf(TimeOnly start) => DurationMinutes is int minutes ? Slot.EndOf(start, minutes) : null;

    public DateOnly FirstDay(DateOnly today) => today > MainEvent.StartDate ? today : MainEvent.StartDate;

    public DateOnly SuggestedDate(DateOnly today)
    {
        var first = FirstDay(today);
        return Slots.LastOrDefault(s => !s.IsCancelled) is { } last && last.Date > first ? last.Date : first;
    }
}