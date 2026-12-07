using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

public sealed record WindowItem(TimeWindowKind Kind, DateOnly OpensOn, DateOnly ClosesOn, TimeWindowState State);

public sealed record EditionListItem(
    int Id, string NamePl, string? NameEn, DateOnly StartDate, DateOnly EndDate, EditionStatus Status, IReadOnlyList<WindowItem> Windows);

public sealed record MainEventItem(
    int Id, string NamePl, string? NameEn, string? DescriptionPl, string? DescriptionEn, DateOnly StartDate, DateOnly EndDate,
    Guid? ImageId = null);

public sealed record EditionDetails(
    int Id,
    string NamePl,
    string? NameEn,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly StartDate,
    DateOnly EndDate,
    EditionStatus Status,
    int ChangeDeadlineDays,
    int ReminderDaysBefore,
    string RowVersion,
    IReadOnlyList<MainEventItem> MainEvents,
    IReadOnlyList<WindowItem> Windows,
    IReadOnlyList<TimeWindowWarning> Warnings,
    Guid? ImageId = null,
    DateTimeOffset? AnonymizedAt = null);

public sealed record EditionContents(int Drafts, int ClosedOffers, int ActiveOffers, int Reservations)
{
    public bool HasOffers => Drafts + ClosedOffers + ActiveOffers > 0;
}

public sealed record EditionInput(
    int? Id, string NamePl, string? NameEn, string? DescriptionPl, string? DescriptionEn, DateOnly StartDate, DateOnly EndDate,
    string? RowVersion);

public sealed record MainEventInput(
    int EditionId, int? Id, string NamePl, string? NameEn, string? DescriptionPl, string? DescriptionEn, DateOnly StartDate,
    DateOnly EndDate);

public sealed record WindowDates(DateOnly OpensOn, DateOnly ClosesOn);

public sealed record ReservationSettingsInput(int EditionId, int ChangeDeadlineDays, int ReminderDaysBefore, string? RowVersion);
public sealed record TimeWindowsInput(int EditionId, WindowDates? OfferSubmission, WindowDates? Approval, WindowDates? Registration);