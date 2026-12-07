using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

public sealed record PathRow(
    int Id,
    string NamePl,
    string? NameEn,
    DateOnly Date,
    PathMode Mode,
    int? Capacity,
    int ReservedPlaces,
    ReservationKinds AllowedKinds,
    bool IsPublished,
    PathStatus Status,
    int Terms,
    int Points);

public sealed record PathList(IReadOnlyList<ScheduleEventOption> Events, int? MainEventId, IReadOnlyList<PathRow> Paths);

public sealed record PathTermRow(
    int SlotId,
    int OfferId,
    string Title,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Place,
    int? Capacity,
    int ReservedPlaces,
    bool IsCancelled);

public sealed record PathPointRow(int Id, TimeOnly StartTime, TimeOnly EndTime, string NamePl, string? NameEn, string? Place);

public sealed record PathEditor(
    int Id,
    int MainEventId,
    PathDetails Details,
    int ReservedPlaces,
    bool IsPublished,
    PathStatus Status,
    string? CancellationMessage,
    Guid? ImageId,
    string Version,
    IReadOnlyList<PathTermRow> Terms,
    IReadOnlyList<PathPointRow> Points,
    bool HadReservations)
{
    public bool HasReservations => ReservedPlaces > 0;

    public bool IsCancelled => Status == PathStatus.Cancelled;

    public bool CanRemove => !HasReservations && !HadReservations;
}

public sealed record SavePathInput(int? PathId, int MainEventId, PathDetails Details, IReadOnlyList<int> SlotIds, string? Version);

public sealed record SavePathPointInput(int PathId, int? PointId, PathPointInput Point);