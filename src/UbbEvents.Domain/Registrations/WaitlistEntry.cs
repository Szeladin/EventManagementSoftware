using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Registrations;

public enum WaitlistStatus
{
    Waiting = 0,
    Booked = 1,
    Expired = 2,
    Left = 3,
}

public sealed class WaitlistEntry
{
    private WaitlistEntry()
    {
    }

    public int Id { get; private set; }
    public string? UserId { get; private set; }
    public int SlotId { get; private set; }
    public ReservationKind Kind { get; private set; }
    public int ParticipantsCount { get; private set; }
    public int GuardiansCount { get; private set; }
    public string? InstitutionName { get; private set; }
    public string? InstitutionAddress { get; private set; }
    public string? GroupDescription { get; private set; }
    public bool NeedsBusParking { get; private set; }
    public WaitlistStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public int? ReservationId { get; private set; }

    public int Places => ParticipantsCount + GuardiansCount;
    public bool IsWaiting => Status == WaitlistStatus.Waiting;

    public ReservationDetails Details => new(
        Kind, ParticipantsCount, GuardiansCount, InstitutionName, InstitutionAddress, GroupDescription, NeedsBusParking);

    public static WaitlistEntry Create(string userId, Slot slot, ReservationDetails details, DateTimeOffset now)
    {
        var sample = Reservation.Create(userId, slot, details, now);
        if (sample.Places > slot.Capacity)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        return new WaitlistEntry
        {
            UserId = userId,
            SlotId = slot.Id,
            Kind = sample.Kind,
            ParticipantsCount = sample.ParticipantsCount,
            GuardiansCount = sample.GuardiansCount,
            InstitutionName = sample.InstitutionName,
            InstitutionAddress = sample.InstitutionAddress,
            GroupDescription = sample.GroupDescription,
            NeedsBusParking = sample.NeedsBusParking,
            Status = WaitlistStatus.Waiting,
            CreatedAt = now,
        };
    }

    public static WaitlistEntry Join(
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

        var entry = Create(account.Id, slot, details, now);
        if (entry.Places <= slot.FreePlaces)
        {
            throw new DomainException(DomainErrors.PlacesAvailable);
        }

        return entry;
    }

    public static bool HasExpired(Edition edition, Slot slot, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        return slot.IsCancelled
            || edition.WindowState(TimeWindowKind.Registration, today) == TimeWindowState.Closed
            || slot.Date < today
            || (slot.Date == today && slot.StartTime <= TimeOnly.FromDateTime(localNow));
    }

    public static WaitlistEntry? FirstThatFits(IEnumerable<WaitlistEntry> entries, int freePlaces) =>
        entries
            .Where(e => e.IsWaiting)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Id)
            .FirstOrDefault(e => e.Places <= freePlaces);

    public Reservation Book(Account account, Slot slot, Edition edition, DateTime localNow, DateTimeOffset now)
    {
        EnsureWaiting();
        if (account.Id != UserId)
        {
            throw new ArgumentException("Konto nie należy do tego zgłoszenia.", nameof(account));
        }

        if (account.IsBlocked)
        {
            throw new DomainException(DomainErrors.AccountBlocked);
        }

        if (!ReservationRules.CanReserve(edition, slot.Date, slot.StartTime, localNow))
        {
            throw new DomainException(DomainErrors.RegistrationUnavailable);
        }

        var reservation = Reservation.Create(account.Id, slot, Details, now);
        Close(WaitlistStatus.Booked, now);
        return reservation;
    }

    public void LinkReservation(int reservationId) => ReservationId = reservationId;

    public void Expire(DateTimeOffset now)
    {
        EnsureWaiting();
        Close(WaitlistStatus.Expired, now);
    }

    public void Leave(DateTimeOffset now)
    {
        EnsureWaiting();
        Close(WaitlistStatus.Left, now);
    }

    private void Close(WaitlistStatus status, DateTimeOffset now)
    {
        Status = status;
        ClosedAt = now;
    }

    private void EnsureWaiting()
    {
        if (!IsWaiting || UserId is null)
        {
            throw new DomainException(DomainErrors.WaitlistNotActive);
        }
    }
}