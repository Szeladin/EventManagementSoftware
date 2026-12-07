namespace UbbEvents.Domain.Offers;

public sealed class OfferHistoryEntry
{
    public const int ChangedFieldsMaxLength = 1000;

    private OfferHistoryEntry()
    {
    }

    internal OfferHistoryEntry(
        OfferHistoryAction action, string? userId, DateTimeOffset at, IReadOnlyList<string>? changedFields, string? note)
    {
        Action = action;
        UserId = userId;
        At = at;
        ChangedFields = changedFields is { Count: > 0 } ? changedFields : null;
        Note = note;
    }

    public long Id { get; private set; }
    public int OfferId { get; private set; }
    public string? UserId { get; private set; }
    public DateTimeOffset At { get; private set; }
    public OfferHistoryAction Action { get; private set; }
    public IReadOnlyList<string>? ChangedFields { get; private set; }
    public string? Note { get; private set; }

    public bool IsReview => Action is OfferHistoryAction.Recommended or OfferHistoryAction.NotRecommended
        or OfferHistoryAction.Accepted or OfferHistoryAction.Rejected or OfferHistoryAction.Returned
        or OfferHistoryAction.ChangeAccepted or OfferHistoryAction.ChangeRejected;
}