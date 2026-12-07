using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Editions;

public sealed class Edition
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int MaxSettingDays = 60;

    private readonly List<MainEvent> mainEvents = [];
    private readonly List<TimeWindow> timeWindows = [];

    private Edition()
    {
    }

    public int Id { get; private set; }
    public string NamePl { get; private set; } = string.Empty;
    public string? NameEn { get; private set; }
    public string? DescriptionPl { get; private set; }
    public string? DescriptionEn { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public bool IsPublished { get; private set; }
    public int ChangeDeadlineDays { get; private set; } = 1;
    public int ReminderDaysBefore { get; private set; } = 1;
    public DateTimeOffset? AnonymizedAt { get; private set; }
    public Guid? ImageId { get; private set; }

    public IReadOnlyCollection<MainEvent> MainEvents => mainEvents;
    public IReadOnlyCollection<TimeWindow> TimeWindows => timeWindows;

    public static Edition Create(
        string namePl, string? nameEn, string? descriptionPl, string? descriptionEn, DateOnly startDate, DateOnly endDate)
    {
        var edition = new Edition();
        edition.UpdateDetails(namePl, nameEn, descriptionPl, descriptionEn, startDate, endDate);
        return edition;
    }

    public void UpdateDetails(
        string namePl, string? nameEn, string? descriptionPl, string? descriptionEn, DateOnly startDate, DateOnly endDate)
    {
        if (endDate < startDate)
        {
            throw new DomainException(DomainErrors.DateRange);
        }

        var follower = SingleEvent is { } only && only.StartDate == StartDate && only.EndDate == EndDate ? only : null;
        if (mainEvents.Any(e => e != follower && (e.StartDate < startDate || e.EndDate > endDate)))
        {
            throw new DomainException(DomainErrors.MainEventOutsideEdition);
        }

        if (follower is not null)
        {
            var sameName = follower.NamePl == NamePl && follower.NameEn == NameEn;
            follower.Change(
                sameName ? namePl : follower.NamePl, sameName ? nameEn : follower.NameEn, follower.DescriptionPl,
                follower.DescriptionEn, startDate, endDate);
        }

        NamePl = Text.Required(namePl, NameMaxLength);
        NameEn = Text.Optional(nameEn, NameMaxLength);
        DescriptionPl = Text.Optional(descriptionPl, DescriptionMaxLength);
        DescriptionEn = Text.Optional(descriptionEn, DescriptionMaxLength);
        StartDate = startDate;
        EndDate = endDate;
    }

    public EditionStatus StatusOn(DateOnly today) =>
        !IsPublished ? EditionStatus.Draft : today > EndDate ? EditionStatus.Finished : EditionStatus.Published;

    public void SetImage(Guid? imageId) => ImageId = imageId;

    public void SetMainEventImage(int mainEventId, Guid? imageId) =>
        (mainEvents.FirstOrDefault(m => m.Id == mainEventId)
            ?? throw new ArgumentException("Wydarzenie nie należy do tej edycji.", nameof(mainEventId))).ImageId = imageId;

    public void UpdateReservationSettings(int changeDeadlineDays, int reminderDaysBefore)
    {
        if (changeDeadlineDays is < 0 or > MaxSettingDays || reminderDaysBefore is < 0 or > MaxSettingDays)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        ChangeDeadlineDays = changeDeadlineDays;
        ReminderDaysBefore = reminderDaysBefore;
    }

    public MainEvent AddMainEvent(
        string namePl, string? nameEn, string? descriptionPl, string? descriptionEn, DateOnly startDate, DateOnly endDate)
    {
        EnsureWithinEdition(startDate, endDate);
        var mainEvent = new MainEvent(namePl, nameEn, descriptionPl, descriptionEn, startDate, endDate);
        mainEvents.Add(mainEvent);
        return mainEvent;
    }

    public bool UpdateMainEvent(
        int mainEventId, string namePl, string? nameEn, string? descriptionPl, string? descriptionEn,
        DateOnly startDate, DateOnly endDate)
    {
        var mainEvent = mainEvents.FirstOrDefault(e => e.Id == mainEventId);
        if (mainEvent is null)
        {
            return false;
        }

        EnsureWithinEdition(startDate, endDate);
        mainEvent.Change(namePl, nameEn, descriptionPl, descriptionEn, startDate, endDate);
        return true;
    }

    public bool RemoveMainEvent(int mainEventId)
    {
        var mainEvent = mainEvents.FirstOrDefault(e => e.Id == mainEventId);
        if (mainEvent is null)
        {
            return false;
        }

        if (IsPublished && mainEvents.Count == 1)
        {
            throw new DomainException(DomainErrors.PublishRequiresMainEvent);
        }

        mainEvents.Remove(mainEvent);
        return true;
    }

    public MainEvent? SingleEvent => mainEvents.Count == 1 ? mainEvents[0] : null;

    public TimeWindow? Window(TimeWindowKind kind) => timeWindows.FirstOrDefault(w => w.Kind == kind);

    public TimeWindowState WindowState(TimeWindowKind kind, DateOnly today) =>
        Window(kind)?.StateOn(today) ?? TimeWindowState.NotSet;

    public bool IsPublicOn(DateOnly today) => IsPublished && EndDate >= today;

    public bool AcceptsOffers(DateOnly today) =>
        IsPublished && WindowState(TimeWindowKind.OfferSubmission, today) == TimeWindowState.Open;

    public bool AcceptsDecisions(DateOnly today) =>
        WindowState(TimeWindowKind.Approval, today) == TimeWindowState.Open;

    public bool AcceptsReservations(DateOnly today) =>
        IsPublished && EndDate >= today && WindowState(TimeWindowKind.Registration, today) == TimeWindowState.Open;

    public void SetTimeWindow(TimeWindowKind kind, DateOnly opensOn, DateOnly closesOn)
    {
        var window = Window(kind);
        if (window is null)
        {
            timeWindows.Add(new TimeWindow(kind, opensOn, closesOn));
        }
        else
        {
            window.Change(opensOn, closesOn);
        }
    }

    public void ClearTimeWindow(TimeWindowKind kind)
    {
        var window = Window(kind);
        if (window is not null)
        {
            timeWindows.Remove(window);
        }
    }

    public IReadOnlyList<TimeWindowWarning> GetTimeWindowWarnings()
    {
        var submission = Window(TimeWindowKind.OfferSubmission);
        var approval = Window(TimeWindowKind.Approval);
        var registration = Window(TimeWindowKind.Registration);
        var warnings = new List<TimeWindowWarning>();

        if (submission is not null && submission.ClosesOn >= StartDate)
        {
            warnings.Add(TimeWindowWarning.SubmissionEndsAfterEditionStart);
        }

        if (submission is not null && approval is not null && approval.ClosesOn < submission.ClosesOn)
        {
            warnings.Add(TimeWindowWarning.ApprovalEndsBeforeSubmission);
        }

        if (approval is not null && registration is not null && registration.OpensOn <= approval.ClosesOn)
        {
            warnings.Add(TimeWindowWarning.RegistrationStartsBeforeApprovalEnds);
        }

        if (registration is not null && registration.ClosesOn > EndDate)
        {
            warnings.Add(TimeWindowWarning.RegistrationEndsAfterEdition);
        }

        return warnings;
    }

    public void Publish()
    {
        if (mainEvents.Count == 0)
        {
            mainEvents.Add(new MainEvent(NamePl, NameEn, null, null, StartDate, EndDate));
        }

        IsPublished = true;
    }

    public void Unpublish(int upcomingReservations)
    {
        if (upcomingReservations > 0)
        {
            throw new DomainException(DomainErrors.EditionHasReservations);
        }

        IsPublished = false;
    }

    public void EnsureCanDelete()
    {
        if (IsPublished)
        {
            throw new DomainException(DomainErrors.EditionPublished);
        }
    }

    private void EnsureWithinEdition(DateOnly startDate, DateOnly endDate)
    {
        if (endDate < startDate)
        {
            throw new DomainException(DomainErrors.DateRange);
        }

        if (startDate < StartDate || endDate > EndDate)
        {
            throw new DomainException(DomainErrors.MainEventOutsideEdition);
        }
    }
}