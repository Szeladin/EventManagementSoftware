using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Reservations;

public sealed record SlotToReserve(Slot Slot, int MainEventId, string Title, string Place);

public sealed record ReserveSlotInput(int SlotId, ReservationDetails Details, bool ClauseAccepted);

public sealed record PathToReserve(EducationPath Path, IReadOnlyList<PathTerm> Terms)
{
    public IReadOnlyList<int> CountingSlots => [.. Terms.Where(t => t.CountsPlaces).Select(t => t.SlotId).Order()];

    public TimeOnly? Start => Active.Count > 0 ? Active.Min(t => t.StartTime) : null;

    public TimeOnly? End => Active.Count > 0 ? Active.Max(t => t.EndTime) : null;

    private List<PathTerm> Active => [.. Terms.Where(t => !t.IsCancelled)];
}

public sealed record ReservePathInput(int PathId, ReservationDetails Details, bool ClauseAccepted);

public sealed record ChangePathReservationInput(int ReservationId, ReservationDetails Details);

public sealed record ReminderCandidate(int ReservationId, DateOnly Date, int DaysBefore, DateTimeOffset CreatedAt);

public sealed record PathReservationForm(
    int PathId,
    string NamePl,
    string? NameEn,
    DateOnly Date,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    string? MeetingPoint,
    PathMode Mode,
    int? FreePlaces,
    ReservationKinds AllowedKinds,
    int MyActiveReservations,
    DateOnly LastChangeDay,
    ReserveBlocker Blocker)
{
    public BookingOptions Booking => new(Blocker, FreePlaces, AllowedKinds);
}

public enum ReserveBlocker
{
    None = 0,
    Full = 1,
    Closed = 2,
    NotReservable = 3,
    AccountBlocked = 4,
    PrivateReserved = 5,
}

public sealed record BookingOptions(ReserveBlocker Blocker, int? FreePlaces, ReservationKinds AllowedKinds)
{
    public bool CanReserve => Blocker == ReserveBlocker.None;

    public bool Allows(ReservationKind kind) => AllowedKinds.Includes(kind);

    public bool Fits(int places) => FreePlaces is not int free || places <= free;
}

public sealed record ReservationForm(
    int SlotId,
    int OfferId,
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Place,
    int Capacity,
    int FreePlaces,
    ReservationKinds AllowedKinds,
    int MyActiveReservations,
    DateOnly LastChangeDay,
    ReserveBlocker Blocker,
    int? MyWaitlistPosition)
{
    public BookingOptions Booking => new(Blocker, FreePlaces, AllowedKinds);

    public bool CanJoinWaitlist => (Blocker is ReserveBlocker.None or ReserveBlocker.Full) && MyWaitlistPosition is null;
}

public sealed record ChangeReservationInput(int ReservationId, ReservationDetails Details);

public sealed record MyReservationRow(
    int Id,
    int? SlotId,
    int? OfferId,
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Place,
    ReservationKind Kind,
    int Participants,
    int Guardians,
    string? InstitutionName,
    string? InstitutionAddress,
    string? GroupDescription,
    bool NeedsBusParking,
    ReservationStatus Status,
    string? CancellationNote,
    bool SlotCancelled,
    int ChangeDeadlineDays,
    int? PathId = null,
    string? TitleEn = null,
    IReadOnlyList<MyPathStep>? Plan = null)
{
    public bool IsPath => PathId is not null;
}

public sealed record MyPathStep(int OfferId, string Title, TimeOnly StartTime, TimeOnly EndTime, bool IsCancelled);

public sealed record MyWaitlistRow(
    int Id,
    int SlotId,
    int OfferId,
    string Title,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Place,
    int Places,
    int Position);

public sealed record MyReservation(MyReservationRow Row, bool CanChange, DateOnly LastChangeDay)
{
    public bool IsUpcoming(DateOnly today) => Row.Date >= today;

    public bool InCalendar(DateOnly today) => Row.Status == ReservationStatus.Confirmed && !Row.SlotCancelled && IsUpcoming(today);
}