using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

public sealed record PanelTermRow(
    int SlotId,
    int OfferId,
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Place,
    int? Capacity,
    int ReservedPlaces,
    ReservationKinds AllowedKinds,
    bool IsCancelled,
    int ActiveReservations);

public sealed record PanelReservationRow(
    int Id,
    string? PersonName,
    string? Email,
    ReservationKind Kind,
    int Participants,
    int Guardians,
    string? InstitutionName,
    string? InstitutionAddress,
    string? GroupDescription,
    bool NeedsBusParking,
    ReservationStatus Status,
    DateTimeOffset CreatedAt,
    string? CancellationNote)
{
    public int Places => Participants + Guardians;

    public bool IsActive => Status == ReservationStatus.Confirmed;
}

public sealed record PanelPathShare(int PathId, string NamePl, string? NameEn, int ReservedPlaces, bool IsCancelled);

public sealed record PanelTerm(
    PanelTermRow Term, int MainEventId, IReadOnlyList<PanelReservationRow> Reservations, IReadOnlyList<PanelPathShare> Paths);

public sealed record PanelPathRow(
    int PathId,
    string NamePl,
    string? NameEn,
    DateOnly Date,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    PathMode Mode,
    int? Capacity,
    int ReservedPlaces,
    bool IsCancelled,
    int ActiveReservations);

public sealed record PanelPath(
    PanelPathRow Path,
    int MainEventId,
    string? MeetingPoint,
    IReadOnlyList<MyPathStep> Plan,
    IReadOnlyList<PanelReservationRow> Reservations);

public sealed record ReservationPanel(
    IReadOnlyList<ScheduleEventOption> Events, int? MainEventId, IReadOnlyList<PanelTermRow> Terms, IReadOnlyList<PanelPathRow> Paths);

public sealed record ChangeCountsInput(int ReservationId, int Participants, int Guardians, string? Note);

public sealed record OrganizerCancelInput(int ReservationId, string? Note);