using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Offers;

public sealed partial class Offer
{
    public void Recommend(bool positive, string? note, string userId, DateTimeOffset now, bool ownAllowed = false)
    {
        EnsureAwaitsReview(userId, ownAllowed);
        if (UnitId is null)
        {
            throw new DomainException(DomainErrors.RecommendationNotApplicable);
        }

        var justification = Text.Optional(note, NoteMaxLength);
        Recommendation = positive ? OfferRecommendation.Recommended : OfferRecommendation.NotRecommended;
        RecommendedById = userId;
        RecommendationNote = justification;
        RecommendedAt = now;
        ChangedAfterRecommendation = false;
        UpdatedAt = now;
        AddHistory(
            positive ? OfferHistoryAction.Recommended : OfferHistoryAction.NotRecommended, userId, now, note: RecommendationNote);
    }

    public void Decide(OfferDecision decision, string? note, string userId, DateTimeOffset now, bool ownAllowed = false)
    {
        EnsureAwaitsReview(userId, ownAllowed);
        var justification = Text.Optional(note, NoteMaxLength);
        var (status, action) = decision switch
        {
            OfferDecision.Accept => (OfferStatus.Accepted, OfferHistoryAction.Accepted),
            OfferDecision.Reject => (OfferStatus.Rejected, OfferHistoryAction.Rejected),
            OfferDecision.Return => (OfferStatus.ReturnedForCorrection, OfferHistoryAction.Returned),
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };

        if (decision != OfferDecision.Accept && justification is null)
        {
            throw new DomainException(DomainErrors.DecisionNoteRequired);
        }

        Status = status;
        DecidedById = userId;
        DecisionNote = justification;
        DecidedAt = now;
        UpdatedAt = now;
        AddHistory(action, userId, now, note: DecisionNote);
    }

    public void CancelByOrganizer(string? reason, string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!IsPlannable)
        {
            throw new DomainException(DomainErrors.OfferNotCancellable);
        }

        var note = Text.Optional(reason, NoteMaxLength) ?? throw new DomainException(DomainErrors.CancelReasonRequired);
        Status = OfferStatus.Cancelled;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.CancelledByOrganizer, userId, now, note: note);
    }

    public void MarkScheduled(string userId, DateTimeOffset now)
    {
        if (Status != OfferStatus.Accepted)
        {
            throw new DomainException(DomainErrors.OfferNotPlannable);
        }

        Status = OfferStatus.Scheduled;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.Scheduled, userId, now);
    }

    public bool ScheduleIfComplete(int activeSlots, string userId, DateTimeOffset now)
    {
        if (Status != OfferStatus.Accepted || activeSlots < RequiredSlots)
        {
            return false;
        }

        MarkScheduled(userId, now);
        return true;
    }

    public void FinishPlanning(int activeSlots, string userId, DateTimeOffset now)
    {
        if (activeSlots == 0)
        {
            throw new DomainException(DomainErrors.ScheduleEmpty);
        }

        MarkScheduled(userId, now);
    }

    public bool UnscheduleIfEmpty(int activeSlots, bool inActivePath, string userId, DateTimeOffset now)
    {
        if (Status != OfferStatus.Scheduled || activeSlots > 0)
        {
            return false;
        }

        if (inActivePath)
        {
            throw new DomainException(DomainErrors.OfferInActivePath);
        }

        MarkUnscheduled(userId, now);
        return true;
    }

    public void MarkCompleted(DateTimeOffset now)
    {
        if (Status != OfferStatus.Scheduled)
        {
            throw new DomainException(DomainErrors.OfferNotPlannable);
        }

        Status = OfferStatus.Completed;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.Completed, null, now);
    }

    public void MarkUnscheduled(string userId, DateTimeOffset now)
    {
        if (Status != OfferStatus.Scheduled)
        {
            throw new DomainException(DomainErrors.OfferNotPlannable);
        }

        Status = OfferStatus.Accepted;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.Unscheduled, userId, now);
    }

    public Guid RemoveImage(string? reason, string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var removed = ImageId ?? throw new DomainException(DomainErrors.OfferHasNoImage);
        var note = Text.Required(reason, NoteMaxLength);
        ImageId = null;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.ImageRemoved, userId, now, note: note);
        return removed;
    }

    private void EnsureAwaitsReview(string userId, bool ownAllowed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (Status != OfferStatus.Submitted)
        {
            throw new DomainException(DomainErrors.OfferNotAwaitingDecision);
        }

        if (userId == AuthorId && !ownAllowed)
        {
            throw new DomainException(DomainErrors.OwnOffer);
        }
    }
}