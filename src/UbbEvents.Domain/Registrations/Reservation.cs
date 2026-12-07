using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Registrations;

public sealed record ReservationDetails(
    ReservationKind Kind,
    int Participants,
    int Guardians = 0,
    string? InstitutionName = null,
    string? InstitutionAddress = null,
    string? GroupDescription = null,
    bool NeedsBusParking = false);

public sealed class Reservation
{
    public const int MaxPrivateParticipants = 10;
    public const int InstitutionNameMaxLength = 200;
    public const int InstitutionAddressMaxLength = 300;
    public const int GroupDescriptionMaxLength = 200;
    public const int NoteMaxLength = 1000;

    private Reservation()
    {
    }

    public int Id { get; private set; }
    public string? UserId { get; private set; }
    public int? SlotId { get; private set; }
    public int? PathId { get; private set; }
    public ReservationKind Kind { get; private set; }
    public int ParticipantsCount { get; private set; }
    public int GuardiansCount { get; private set; }
    public string? InstitutionName { get; private set; }
    public string? InstitutionAddress { get; private set; }
    public string? GroupDescription { get; private set; }
    public bool NeedsBusParking { get; private set; }
    public ReservationStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancellationNote { get; private set; }
    public DateTimeOffset? ReminderSentAt { get; private set; }

    public int Places => ParticipantsCount + GuardiansCount;
    public bool IsActive => Status == ReservationStatus.Confirmed;

    public static Reservation Book(
        Account account, Slot slot, Edition edition, ReservationDetails details, DateTime localNow, DateTimeOffset now)
    {
        if (account.IsBlocked)
        {
            throw new DomainException(DomainErrors.AccountBlocked);
        }

        if (!ReservationRules.CanReserve(edition, slot.Date, slot.StartTime, localNow))
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }

        return Create(account.Id, slot, details, now);
    }

    public static Reservation Create(string userId, Slot slot, ReservationDetails details, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!slot.AcceptsReservations)
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }

        if (!slot.Allows(details.Kind))
        {
            throw new DomainException(DomainErrors.ReservationKindNotAllowed);
        }

        return New(userId, slot.Id, null, details, now);
    }

    public static Reservation Book(
        Account account, EducationPath path, TimeOnly start, Edition edition, ReservationDetails details, DateTime localNow,
        DateTimeOffset now)
    {
        if (account.IsBlocked)
        {
            throw new DomainException(DomainErrors.AccountBlocked);
        }

        if (!ReservationRules.CanReserve(edition, path.Date, start, localNow))
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }

        return Create(account.Id, path, details, now);
    }

    public static Reservation Create(string userId, EducationPath path, ReservationDetails details, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!path.AcceptsReservations)
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }

        if (!path.Allows(details.Kind))
        {
            throw new DomainException(DomainErrors.ReservationKindNotAllowed);
        }

        return New(userId, null, path.Id, details, now);
    }

    public int Change(ReservationDetails details)
    {
        EnsureActive();
        if (details.Kind != Kind)
        {
            throw new DomainException(DomainErrors.ReservationKindNotAllowed);
        }

        var before = Places;
        Apply(details);
        return Places - before;
    }

    public int ChangeByOwner(ReservationDetails details, Slot slot, Edition edition, DateTime localNow)
    {
        EnsureChangeable(slot, edition.ChangeDeadlineDays, localNow);
        if (slot.IsCancelled)
        {
            throw new DomainException(DomainErrors.SlotCancelled);
        }

        EnsureMayGrow(details, edition, localNow);
        return Change(details);
    }

    public void CancelByOwner(Slot slot, int changeDeadlineDays, DateTime localNow, DateTimeOffset now)
    {
        EnsureChangeable(slot, changeDeadlineDays, localNow);
        Cancel(byOrganizer: false, null, now);
    }

    public int ChangeByOwner(
        ReservationDetails details, EducationPath path, TimeOnly? start, Edition edition, DateTime localNow)
    {
        EnsureChangeable(path, start, edition.ChangeDeadlineDays, localNow);
        EnsureMayGrow(details, edition, localNow);
        return Change(details);
    }

    public void CancelByOwner(EducationPath path, TimeOnly? start, int changeDeadlineDays, DateTime localNow, DateTimeOffset now)
    {
        EnsureChangeable(path, start, changeDeadlineDays, localNow);
        Cancel(byOrganizer: false, null, now);
    }

    public int ChangeCounts(int participants, int guardians) =>
        Change(new ReservationDetails(
            Kind, participants, guardians, InstitutionName, InstitutionAddress, GroupDescription, NeedsBusParking));

    public void Cancel(bool byOrganizer, string? note, DateTimeOffset now)
    {
        EnsureActive();
        var text = Text.Optional(note, NoteMaxLength);
        Status = byOrganizer ? ReservationStatus.CancelledByOrganizer : ReservationStatus.CancelledByUser;
        CancelledAt = now;
        CancellationNote = text;
    }

    public void MarkReminded(DateTimeOffset now)
    {
        EnsureActive();
        ReminderSentAt = now;
    }

    public void ResetReminder() => ReminderSentAt = null;

    public void Detach()
    {
        UserId = null;
        GroupDescription = null;
        CancellationNote = null;
    }

    public int ReleaseForAccountDeletion(bool upcoming, DateTimeOffset now)
    {
        var released = 0;
        if (upcoming && IsActive)
        {
            released = Places;
            Cancel(byOrganizer: false, null, now);
        }

        Detach();
        return released;
    }

    private static Reservation New(string userId, int? slotId, int? pathId, ReservationDetails details, DateTimeOffset now)
    {
        var reservation = new Reservation
        {
            UserId = userId,
            SlotId = slotId,
            PathId = pathId,
            Kind = details.Kind,
            Status = ReservationStatus.Confirmed,
            CreatedAt = now,
        };
        reservation.Apply(details);
        return reservation;
    }

    private void EnsureChangeable(Slot slot, int changeDeadlineDays, DateTime localNow)
    {
        if (slot.Id != SlotId)
        {
            throw new ArgumentException("Termin nie należy do tej rezerwacji.", nameof(slot));
        }

        EnsureActive();
        if (!ReservationRules.CanChange(slot.Date, slot.StartTime, changeDeadlineDays, localNow))
        {
            throw new DomainException(DomainErrors.ChangeDeadlinePassed);
        }
    }

    private void EnsureChangeable(EducationPath path, TimeOnly? start, int changeDeadlineDays, DateTime localNow)
    {
        if (path.Id != PathId)
        {
            throw new ArgumentException("Ścieżka nie należy do tej rezerwacji.", nameof(path));
        }

        EnsureActive();
        if (!path.IsActive)
        {
            throw new DomainException(DomainErrors.PathCancelled);
        }

        if (!ReservationRules.CanChange(path.Date, start, changeDeadlineDays, localNow))
        {
            throw new DomainException(DomainErrors.ChangeDeadlinePassed);
        }
    }

    private void EnsureMayGrow(ReservationDetails details, Edition edition, DateTime localNow)
    {
        if (details.Participants + details.Guardians > Places && !edition.AcceptsReservations(DateOnly.FromDateTime(localNow)))
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new DomainException(DomainErrors.ReservationNotActive);
        }
    }

    private void Apply(ReservationDetails details)
    {
        if (details.Kind == ReservationKind.Private)
        {
            if (details.Participants is < 1 or > MaxPrivateParticipants || details.Guardians != 0)
            {
                throw new DomainException(DomainErrors.ValueOutOfRange);
            }

            ParticipantsCount = details.Participants;
            GuardiansCount = 0;
            InstitutionName = null;
            InstitutionAddress = null;
            GroupDescription = null;
            NeedsBusParking = false;
            return;
        }

        if (details.Participants < 1 || details.Guardians < 0 || (long)details.Participants + details.Guardians > Slot.MaxCapacity)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        var name = Text.Required(details.InstitutionName, InstitutionNameMaxLength);
        var address = Text.Optional(details.InstitutionAddress, InstitutionAddressMaxLength);
        var description = Text.Optional(details.GroupDescription, GroupDescriptionMaxLength);

        ParticipantsCount = details.Participants;
        GuardiansCount = details.Guardians;
        InstitutionName = name;
        InstitutionAddress = address;
        GroupDescription = description;
        NeedsBusParking = details.NeedsBusParking;
    }
}