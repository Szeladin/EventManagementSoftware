using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public sealed record OfferInput(
    int? Id,
    string? RowVersion,
    OfferContent Content,
    IReadOnlyList<OfferLeaderData> Leaders,
    IReadOnlyList<OfferEquipmentData> Equipment);

public sealed record MyOfferListItem(
    int Id,
    string Title,
    OfferStatus Status,
    string EditionNamePl,
    string? EditionNameEn,
    string MainEventNamePl,
    string? MainEventNameEn,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt,
    bool HasPendingChange);

public sealed record MyOffers(IReadOnlyList<MyOfferListItem> Offers, bool SubmissionOpen);

public sealed record NamedOption(int Id, string NamePl, string? NameEn);

public sealed record ActivityTypeOption(int Id, string NamePl, string? NameEn, bool HasSchedule, bool HasParticipantLimit);

public sealed record LocationOption(int Id, string Name, string? BuildingName, int? EditionId, int? Capacity)
{
    public bool IsTooSmallFor(int? participants) => participants > Capacity;
}

public sealed record OfferEditionOption(
    int Id, string NamePl, string? NameEn, DateOnly? SubmissionClosesOn, IReadOnlyList<NamedOption> MainEvents);

public sealed record OfferFormOptions(
    IReadOnlyList<OfferEditionOption> Editions,
    IReadOnlyList<ActivityTypeOption> ActivityTypes,
    IReadOnlyList<NamedOption> Units,
    IReadOnlyList<NamedOption> ScienceFields,
    IReadOnlyList<NamedOption> TargetGroups,
    IReadOnlyList<NamedOption> EquipmentTypes,
    IReadOnlyList<LocationOption> Locations,
    OfferLeaderData? Self = null);

public sealed record OfferHistoryItem(
    DateTimeOffset At, OfferHistoryAction Action, IReadOnlyList<string> ChangedFields, string? Note, string? UserId = null, bool OwnReview = false);

public sealed record OfferDetails(
    int Id,
    OfferStatus Status,
    string RowVersion,
    OfferContent Content,
    IReadOnlyList<OfferLeaderData> Leaders,
    IReadOnlyList<OfferEquipmentData> Equipment,
    int EditionId,
    string EditionNamePl,
    string? EditionNameEn,
    string MainEventNamePl,
    string? MainEventNameEn,
    bool IsEditable,
    bool CanSubmit,
    bool CanWithdraw,
    bool SubmissionOpen,
    string? DecisionNote,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SubmittedAt,
    IReadOnlyList<OfferHistoryItem> History,
    bool AcceptsChangeRequests,
    bool EventEnded,
    OfferChangeView? PendingChange,
    OfferLastChange? LastChange,
    IReadOnlyList<OfferCommentItem> Comments,
    IReadOnlyList<TermLine> Terms);

public sealed record OfferCommentItem(
    long Id, string? AuthorId, string? AuthorName, bool ByOfferAuthor, string Content, DateTimeOffset CreatedAt);

public sealed record OfferChangeView(DateTimeOffset RequestedAt, IReadOnlyList<string> Fields, OfferChange Proposed);

public sealed record OfferLastChange(bool Accepted, string? Note, DateTimeOffset DecidedAt);

public sealed record MyOffer(
    OfferDetails Offer, bool CanEdit, bool CanSubmit, bool CanCancel, bool CanRevise, bool CanWithdrawChange);

