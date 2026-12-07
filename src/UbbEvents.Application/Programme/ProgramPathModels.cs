using UbbEvents.Application.Offers;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Programme;

public sealed record ProgramPath(
    int Id,
    int MainEventId,
    string NamePl,
    string? NameEn,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly Date,
    string? MeetingPoint,
    TimeOnly? MeetingTime,
    PathMode Mode,
    ReservationKinds AllowedKinds,
    int? FreePlaces,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    int Activities,
    Guid? ImageId,
    IReadOnlyList<int> SlotIds)
{
    public bool IsFull => FreePlaces == 0;

    public bool HasFreePlaces => AllowedKinds != ReservationKinds.None && !IsFull;

    public bool CanReserveOn(TimeWindowState registration, DateTime localNow) =>
        registration == TimeWindowState.Open && AllowedKinds != ReservationKinds.None && !IsFull
        && StartTime is TimeOnly start && !ReservationRules.HasStarted(Date, start, localNow);
}

public enum PlanItemKind
{
    Activity = 0,
    Point = 1,
}

public sealed record ProgramPlanItem(
    PlanItemKind Kind,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string NamePl,
    string? NameEn,
    int? OfferId,
    string? Place,
    bool IsCancelled);

public sealed record ProgramPathPage(
    ProgramPath Path,
    NamedOption Edition,
    NamedOption MainEvent,
    bool OneEvent,
    TimeWindowState Registration,
    DateOnly? RegistrationOpensOn,
    DateOnly? RegistrationClosesOn,
    IReadOnlyList<ProgramPlanItem> Plan)
{
    public bool CanReserve { get; init; }
}