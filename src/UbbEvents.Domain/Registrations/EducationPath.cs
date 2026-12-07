using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Domain.Registrations;

public sealed partial class EducationPath
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int MeetingPointMaxLength = 200;
    public const int MaxSlots = 12;
    public const int MaxPoints = 12;
    public const int CancellationMessageMaxLength = 1000;

    private readonly List<PathSlot> slots = [];
    private readonly List<PathPoint> points = [];

    private EducationPath()
    {
    }

    public int Id { get; private set; }
    public int MainEventId { get; private set; }
    public string NamePl { get; private set; } = string.Empty;
    public string? NameEn { get; private set; }
    public string? DescriptionPl { get; private set; }
    public string? DescriptionEn { get; private set; }
    public DateOnly Date { get; private set; }
    public string? MeetingPoint { get; private set; }
    public TimeOnly? MeetingTime { get; private set; }
    public PathMode Mode { get; private set; }
    public int? Capacity { get; private set; }
    public int ReservedPlaces { get; private set; }
    public ReservationKinds AllowedKinds { get; private set; } = ReservationKinds.Group;
    public bool IsPublished { get; private set; }
    public PathStatus Status { get; private set; }
    public string? CancellationMessage { get; private set; }
    public Guid? ImageId { get; private set; }

    public IReadOnlyCollection<PathSlot> Slots => slots;
    public IReadOnlyCollection<PathPoint> Points => points;

    public bool IsActive => Status == PathStatus.Active;
    public bool AcceptsReservations => IsActive && IsPublished && AllowedKinds != ReservationKinds.None;

    public static EducationPath Create(MainEvent mainEvent, PathDetails details, IReadOnlyCollection<PathTerm> terms)
    {
        var path = new EducationPath { MainEventId = mainEvent.Id };
        path.Update(mainEvent, details, terms);
        return path;
    }

    public bool Allows(ReservationKind kind) => AcceptsReservations && AllowedKinds.Includes(kind);

    public int? OwnFreePlaces => Mode == PathMode.Exclusive
        ? (ReservedPlaces == 0 ? null : 0)
        : Math.Max(0, (Capacity ?? 0) - ReservedPlaces);

    public void Update(
        MainEvent mainEvent, PathDetails details, IReadOnlyCollection<PathTerm> terms, ReservationKinds reserved = ReservationKinds.None)
    {
        EnsureActive();
        if (mainEvent.Id != MainEventId || details.Date < mainEvent.StartDate || details.Date > mainEvent.EndDate)
        {
            throw new DomainException(DomainErrors.PathOutsideEvent);
        }

        if ((details.AllowedKinds & ~ReservationKinds.All) != 0)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        if (!details.AllowedKinds.Covers(reserved))
        {
            throw new DomainException(DomainErrors.KindHasReservations);
        }

        var capacity = details.Mode == PathMode.Limited ? details.Capacity : null;
        if (details.Mode == PathMode.Limited && capacity is not (>= 1 and <= Slot.MaxCapacity))
        {
            throw new DomainException(DomainErrors.PathCapacityRequired);
        }

        var wanted = terms.Select(t => t.SlotId).Distinct().Order().ToList();
        var sameSlots = slots.Select(s => s.SlotId).Order().SequenceEqual(wanted);
        if (ReservedPlaces > 0)
        {
            EnsureKeepsReservations(details, capacity, sameSlots);
        }

        if (wanted.Count != terms.Count || terms.Count > MaxSlots)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        if (!sameSlots && terms.Any(t => t.IsCancelled))
        {
            throw new DomainException(DomainErrors.PathSlotsMismatch);
        }

        EnsureFits(details.Date, terms);
        var namePl = Text.Required(details.NamePl, NameMaxLength);
        var nameEn = Text.Optional(details.NameEn, NameMaxLength);
        var descriptionPl = Text.Optional(details.DescriptionPl, DescriptionMaxLength);
        var descriptionEn = Text.Optional(details.DescriptionEn, DescriptionMaxLength);
        var meetingPoint = Text.Optional(details.MeetingPoint, MeetingPointMaxLength);

        NamePl = namePl;
        NameEn = nameEn;
        DescriptionPl = descriptionPl;
        DescriptionEn = descriptionEn;
        Date = details.Date;
        MeetingPoint = meetingPoint;
        MeetingTime = details.MeetingTime;
        Mode = details.Mode;
        Capacity = capacity;
        AllowedKinds = details.AllowedKinds;
        if (!sameSlots)
        {
            slots.Clear();
            slots.AddRange(wanted.Select(id => new PathSlot(id)));
        }

        if (slots.Count == 0)
        {
            IsPublished = false;
        }
    }

    public void EnsureFits(IReadOnlyCollection<PathTerm> terms) => EnsureFits(Date, terms);

    public void Publish()
    {
        EnsureActive();
        if (slots.Count == 0)
        {
            throw new DomainException(DomainErrors.PathEmpty);
        }

        IsPublished = true;
    }

    public void Unpublish()
    {
        EnsureActive();
        if (ReservedPlaces > 0)
        {
            throw new DomainException(DomainErrors.PathHasReservations);
        }

        IsPublished = false;
    }

    public void SetImage(Guid? imageId) => ImageId = imageId;

    public void EnsureRemovable()
    {
        if (ReservedPlaces > 0)
        {
            throw new DomainException(DomainErrors.PathHasReservations);
        }
    }

    public void Cancel(string? message)
    {
        EnsureActive();
        var text = Text.Optional(message, CancellationMessageMaxLength);
        Status = PathStatus.Cancelled;
        CancellationMessage = text;
    }

    public void Restore(DateOnly today, bool termsActive)
    {
        if (IsActive)
        {
            throw new DomainException(DomainErrors.PathNotCancelled);
        }

        if (!Slot.CanTakePlaceOn(Date, today))
        {
            throw new DomainException(DomainErrors.RestorePast);
        }

        if (!termsActive)
        {
            throw new DomainException(DomainErrors.PathRestoreTerms);
        }

        Status = PathStatus.Active;
        CancellationMessage = null;
        ReservedPlaces = 0;
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new DomainException(DomainErrors.PathCancelled);
        }
    }

    private void EnsureFits(DateOnly date, IReadOnlyCollection<PathTerm> terms)
    {
        if (terms.Any(t => t.MainEventId != MainEventId || t.Date != date))
        {
            throw new DomainException(DomainErrors.PathSlotsMismatch);
        }

        var ordered = terms.Where(t => !t.IsCancelled).OrderBy(t => t.StartTime).ToList();
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i].StartTime < ordered[i - 1].EndTime)
            {
                throw new DomainException(DomainErrors.PathSlotsOverlap);
            }
        }
    }

    private void EnsureKeepsReservations(PathDetails details, int? capacity, bool sameSlots)
    {
        if (details.Date != Date || details.Mode != Mode || !sameSlots)
        {
            throw new DomainException(DomainErrors.PathHasReservations);
        }

        if (capacity is int limit && limit < ReservedPlaces)
        {
            throw new DomainException(DomainErrors.CapacityBelowReserved);
        }
    }
}