using UbbEvents.Application.Offers;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Programme;

public enum ProgramScope
{
    All = 0,
    OpenAccess = 1,
    FreePlaces = 2,
}

public sealed record ProgramFilter(
    DateOnly? Day = null,
    int? UnitId = null,
    int? ScienceFieldId = null,
    int? ActivityTypeId = null,
    int? TargetGroupId = null,
    string? Search = null,
    ProgramScope Scope = ProgramScope.All,
    int? MainEventId = null);

public enum TermBooking
{
    None = 0,
    Reserve = 1,
    Waitlist = 2,
}

public sealed record ProgramTerm(
    int SlotId,
    int OfferId,
    int MainEventId,
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string LocationName,
    string? BuildingName,
    int? Capacity,
    int ReservedPlaces,
    ReservationKinds AllowedKinds,
    bool IsCancelled,
    bool InPath,
    int? ActivityTypeId,
    string? ActivityTypeNamePl,
    string? ActivityTypeNameEn,
    int? UnitId,
    string? UnitNamePl,
    string? UnitNameEn,
    int? TargetGroupId,
    string? TargetGroupNamePl,
    string? TargetGroupNameEn,
    int? ScienceFieldId,
    Guid? ImageId,
    string? CancellationMessage = null)
{
    public bool AcceptsReservations => Slot.TakesReservations(IsCancelled, Capacity, AllowedKinds);

    public bool OnlyInPath => !IsCancelled && Capacity is not null && AllowedKinds == ReservationKinds.None && InPath;

    public int FreePlaces => Slot.FreePlacesOf(Capacity, ReservedPlaces);

    public bool IsOpenAccess => !IsCancelled && !AcceptsReservations && !OnlyInPath;

    public bool HasFreePlaces => AcceptsReservations && FreePlaces > 0;

    public TermBooking Booking { get; init; }

    public TermBooking BookingOn(TimeWindowState registration, DateTime localNow) =>
        registration != TimeWindowState.Open || !AcceptsReservations || ReservationRules.HasStarted(Date, StartTime, localNow)
            ? TermBooking.None
            : FreePlaces > 0 ? TermBooking.Reserve : TermBooking.Waitlist;
}

public sealed record ProgramEvent(int Id, string NamePl, string? NameEn, Guid? ImageId);

public sealed record ProgramSource(
    NamedOption Edition,
    IReadOnlyList<ProgramEvent> MainEvents,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly StartDate,
    DateOnly EndDate,
    Guid? ImageId,
    TimeWindowState Registration,
    DateOnly? RegistrationOpensOn,
    DateOnly? RegistrationClosesOn,
    IReadOnlyList<NamedOption> Units,
    IReadOnlyList<NamedOption> ScienceFields,
    IReadOnlyList<NamedOption> ActivityTypes,
    IReadOnlyList<NamedOption> TargetGroups,
    IReadOnlyList<ProgramTerm> Terms,
    IReadOnlyList<ProgramPath> Paths);

public sealed record ProgramStats(int Activities, int FreePlaces);

public sealed record ProgramPage(
    NamedOption Edition,
    IReadOnlyList<ProgramEvent> MainEvents,
    int? MainEventId,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<NamedOption> Units,
    IReadOnlyList<NamedOption> ScienceFields,
    IReadOnlyList<NamedOption> ActivityTypes,
    IReadOnlyList<NamedOption> TargetGroups,
    bool HasAnyTerms,
    bool TakesReservations,
    TimeWindowState Registration,
    DateOnly? RegistrationOpensOn,
    DateOnly? RegistrationClosesOn,
    IReadOnlyList<ProgramTerm> Terms,
    IReadOnlyList<ProgramPath> Paths,
    Guid? ImageId,
    ProgramStats Stats,
    DateTime Now);

public sealed record ProgramActivity(
    int OfferId,
    string Title,
    string? Description,
    NamedOption Edition,
    NamedOption MainEvent,
    NamedOption? ActivityType,
    NamedOption? Unit,
    NamedOption? ScienceField,
    NamedOption? TargetGroup,
    IReadOnlyList<string> Leaders,
    Guid? ImageId,
    bool OneEvent,
    TimeWindowState Registration,
        DateOnly? RegistrationOpensOn,
    DateOnly? RegistrationClosesOn,
    IReadOnlyList<ProgramTerm> Terms,
    IReadOnlyDictionary<int, int> Waiting,
    IReadOnlyDictionary<int, IReadOnlyList<NamedOption>> Paths);