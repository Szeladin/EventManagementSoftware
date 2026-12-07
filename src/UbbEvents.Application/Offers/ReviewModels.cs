using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public enum OfferWorklist
{
    All = 0,
    ToRecommend = 1,
    ToDecide = 2,
    AwaitingReply = 3,
    ChangeRequests = 4,
}

public enum OfferSort
{
    NewestFirst = 0,
    OldestFirst = 1,
    Title = 2,
}

public sealed record OfferReviewFilter(
    string? Search = null,
    int? EditionId = null,
    int? UnitId = null,
    int? ActivityTypeId = null,
    OfferStatus? Status = null,
    OfferRecommendation? Recommendation = null,
    OfferWorklist Worklist = OfferWorklist.All,
    OfferSort Sort = OfferSort.NewestFirst,
    bool AllEditions = false,
    IReadOnlyList<int>? Ids = null,
    int? MainEventId = null);

public sealed record OfferReviewListItem(
    int Id,
    string Title,
    OfferStatus Status,
    OfferRecommendation Recommendation,
    bool ChangedAfterRecommendation,
    bool HasUnit,
    string EditionNamePl,
    string? EditionNameEn,
    string MainEventNamePl,
    string? MainEventNameEn,
    string? UnitNamePl,
    string? UnitNameEn,
    string? ActivityTypeNamePl,
    string? ActivityTypeNameEn,
    string? AuthorName,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset UpdatedAt,
    bool HasPendingChange,
    bool AwaitingReply);

public sealed record OfferReviewPage(IReadOnlyList<OfferReviewListItem> Items, int Total);

public sealed record ReviewEventOption(int Id, int EditionId, string NamePl, string? NameEn);

public sealed record OfferReviewOptions(
    IReadOnlyList<NamedOption> Editions,
    IReadOnlyList<NamedOption> Units,
    IReadOnlyList<NamedOption> ActivityTypes,
    IReadOnlyList<ReviewEventOption> MainEvents,
    bool CanRecommend = false,
    bool CanDecide = false);

public sealed record OfferReviewDetails(
    OfferDetails Offer,
    string? AuthorId,
    string? AuthorName,
    string? AuthorEmail,
    OfferRecommendation Recommendation,
    string? RecommendationNote,
    string? RecommendedById,
    DateTimeOffset? RecommendedAt,
    bool ChangedAfterRecommendation,
    string? DecidedById,
    DateTimeOffset? DecidedAt,
    TimeWindowState ApprovalWindow,
    DateOnly? ApprovalOpensOn,
    DateOnly? ApprovalClosesOn,
    IReadOnlyDictionary<string, string> Names,
    OfferFormOptions Options,
    OfferChangeImpact? ChangeImpact = null);

public sealed record OfferChangeImpact(int Terms, int TermsToMove, int ReservationsToNotify, int TermsOverNewLimit);

public enum ChangeBlockKind
{
    Location = 0,
    Leader = 1,
    Path = 2,
    TimeRange = 3,
}

public sealed record ChangeBlock(
    ChangeBlockKind Kind,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? OtherTitle = null,
    TimeOnly? OtherStartTime = null,
    TimeOnly? OtherEndTime = null,
    string? LeaderName = null,
    string? LocationName = null);

public sealed record OfferChangeDecision(string? Error, IReadOnlyList<ChangeBlock> Blocks)
{
    public static readonly OfferChangeDecision Success = new(null, []);

    public bool Succeeded => Error is null;
}
public sealed record OfferForReview(
    OfferReviewDetails Review, bool IsOwn, bool ReviewsOwn, bool CanRecommend, bool CanDecide, bool CanDecideChange, bool CanRemoveImage, bool CanCancel);
public sealed record RecommendationInput(int OfferId, string? RowVersion, bool Positive, string? Note);

public sealed record DecisionInput(int OfferId, string? RowVersion, OfferDecision Decision, string? Note);
public sealed record ChangeDecisionInput(int OfferId, string? RowVersion, bool Accept, string? Note);

public sealed record ImageRemovalInput(int OfferId, string? Reason);

public sealed record OfferCancelInput(int OfferId, string? RowVersion, string? Reason, string? Message);

public sealed record OfferCancelPreview(int Terms, int Reservations, IReadOnlyList<string> Paths);

public sealed record BulkAcceptItem(int Id, DateTimeOffset UpdatedAt);

public sealed record BulkAcceptSkip(int Id, string Reason);

public sealed record BulkAcceptResult(int Accepted, IReadOnlyList<BulkAcceptSkip> Skipped);