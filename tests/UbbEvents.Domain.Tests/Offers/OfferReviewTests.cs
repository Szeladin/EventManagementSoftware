using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Offers;

public class OfferReviewTests
{
    private const string Author = "author-1";
    private const string UnitCoordinator = "coordinator-unit";
    private const string EventCoordinator = "coordinator-event";
    private static readonly DateTimeOffset Now = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly OfferLeaderData Leader = new(null, "Anna", "Nowak", "anna.nowak@example.com");
    private static readonly ActivityType Workshop =
        (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);

    private static OfferContent Content(int? unitId = 7) => new(
        MainEventId: 1,
        ActivityTypeId: 0,
        UnitId: unitId,
        ScienceFieldId: 2,
        TargetGroupId: 3,
        Title: "Drukowanie 3D",
        Description: "Projekt i wydruk prostego elementu.",
        DurationMinutes: 90,
        Repetitions: 3,
        MaxParticipants: 25,
        PreferredLocationId: null,
        MaterialsNote: null);

    private static Offer Draft(int? unitId = 7) => Offer.Create(Author, Content(unitId), Workshop, [Leader], [], Now);

    private static Offer Submitted(int? unitId = 7)
    {
        var offer = Draft(unitId);
        offer.Submit(Workshop, Author, Now);
        return offer;
    }

    private static Offer Accepted()
    {
        var offer = Submitted();
        offer.Decide(OfferDecision.Accept, null, EventCoordinator, Now);
        return offer;
    }

    [Theory]
    [InlineData(2, false, OfferStatus.Accepted)]
    [InlineData(3, true, OfferStatus.Scheduled)]
    [InlineData(4, true, OfferStatus.Scheduled)]
    public void OfferIsScheduledOnceItHasAllDeclaredSlots(int active, bool scheduled, OfferStatus status)
    {
        var offer = Accepted();

        Assert.Equal(scheduled, offer.ScheduleIfComplete(active, EventCoordinator, Now));
        Assert.Equal(status, offer.Status);
    }

    [Theory]
    [InlineData(1, false, OfferStatus.Scheduled)]
    [InlineData(0, true, OfferStatus.Accepted)]
    public void OfferLeavesScheduleWithItsLastActiveSlot(int active, bool unscheduled, OfferStatus status)
    {
        var offer = Accepted();
        offer.ScheduleIfComplete(3, EventCoordinator, Now);

        Assert.Equal(unscheduled, offer.UnscheduleIfEmpty(active, inActivePath: false, EventCoordinator, Now));
        Assert.Equal(status, offer.Status);
    }

    [Fact]
    public void OfferInActivePathKeepsItsLastActiveSlot()
    {
        var offer = Accepted();
        offer.ScheduleIfComplete(3, EventCoordinator, Now);

        Assert.False(offer.UnscheduleIfEmpty(1, inActivePath: true, EventCoordinator, Now));
        var ex = Assert.Throws<DomainException>(() => offer.UnscheduleIfEmpty(0, inActivePath: true, EventCoordinator, Now));

        Assert.Equal(DomainErrors.OfferInActivePath, ex.Code);
        Assert.Equal(OfferStatus.Scheduled, offer.Status);
    }

    [Fact]
    public void ScheduledOfferIsNotScheduledAgain()
    {
        var offer = Accepted();
        offer.ScheduleIfComplete(3, EventCoordinator, Now);

        Assert.False(offer.ScheduleIfComplete(4, EventCoordinator, Now));
    }

    [Fact]
    public void PlanningCanFinishWithFewerSlotsButNotWithNone()
    {
        var empty = Accepted();
        var partial = Accepted();

        var ex = Assert.Throws<DomainException>(() => empty.FinishPlanning(0, EventCoordinator, Now));
        partial.FinishPlanning(1, EventCoordinator, Now);

        Assert.Equal(DomainErrors.ScheduleEmpty, ex.Code);
        Assert.Equal(OfferStatus.Scheduled, partial.Status);
    }

    [Fact]
    public void RecommendationKeepsStatusAndStoresNote()
    {
        var offer = Submitted();

        offer.Recommend(true, "  Zgodne z profilem wydziału.  ", UnitCoordinator, Now.AddHours(1));

        Assert.Equal(OfferStatus.Submitted, offer.Status);
        Assert.Equal(OfferRecommendation.Recommended, offer.Recommendation);
        Assert.Equal(UnitCoordinator, offer.RecommendedById);
        Assert.Equal("Zgodne z profilem wydziału.", offer.RecommendationNote);
        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.Recommended, entry.Action);
        Assert.Equal("Zgodne z profilem wydziału.", entry.Note);
    }

    [Fact]
    public void RecommendationCanBeChangedBeforeDecision()
    {
        var offer = Submitted();
        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(1));

        offer.Recommend(false, "Brak sali.", UnitCoordinator, Now.AddHours(2));

        Assert.Equal(OfferRecommendation.NotRecommended, offer.Recommendation);
        Assert.Equal(OfferHistoryAction.NotRecommended, offer.History.Last().Action);
    }

    [Fact]
    public void OfferWithoutUnitCannotBeRecommended()
    {
        var offer = Submitted(unitId: null);

        var ex = Assert.Throws<DomainException>(() => offer.Recommend(true, null, UnitCoordinator, Now));

        Assert.Equal(DomainErrors.RecommendationNotApplicable, ex.Code);
    }

    [Fact]
    public void DraftCannotBeReviewed()
    {
        var offer = Draft();

        Assert.Equal(
            DomainErrors.OfferNotAwaitingDecision,
            Assert.Throws<DomainException>(() => offer.Recommend(true, null, UnitCoordinator, Now)).Code);
        Assert.Equal(
            DomainErrors.OfferNotAwaitingDecision,
            Assert.Throws<DomainException>(() => offer.Decide(OfferDecision.Accept, null, EventCoordinator, Now)).Code);
    }

    [Fact]
    public void AuthorReviewsOwnOfferOnlyWhenAllowed()
    {
        var offer = Submitted();

        offer.Recommend(true, null, Author, Now, ownAllowed: true);
        offer.Decide(OfferDecision.Accept, null, Author, Now, ownAllowed: true);

        Assert.Equal((OfferRecommendation.Recommended, OfferStatus.Accepted), (offer.Recommendation, offer.Status));
        Assert.Equal([OfferHistoryAction.Recommended, OfferHistoryAction.Accepted], offer.History.Where(h => h.IsReview).Select(h => h.Action));
    }

    [Fact]
    public void AuthorCannotReviewOwnOffer()
    {
        var offer = Submitted();

        Assert.Equal(
            DomainErrors.OwnOffer,
            Assert.Throws<DomainException>(() => offer.Recommend(true, null, Author, Now)).Code);
        Assert.Equal(
            DomainErrors.OwnOffer,
            Assert.Throws<DomainException>(() => offer.Decide(OfferDecision.Accept, null, Author, Now)).Code);
    }

    [Theory]
    [InlineData(OfferDecision.Accept, OfferStatus.Accepted, OfferHistoryAction.Accepted)]
    [InlineData(OfferDecision.Reject, OfferStatus.Rejected, OfferHistoryAction.Rejected)]
    [InlineData(OfferDecision.Return, OfferStatus.ReturnedForCorrection, OfferHistoryAction.Returned)]
    public void DecisionSetsStatusAndHistory(OfferDecision decision, OfferStatus status, OfferHistoryAction action)
    {
        var offer = Submitted();

        offer.Decide(decision, "Uzasadnienie.", EventCoordinator, Now.AddDays(1));

        Assert.Equal(status, offer.Status);
        Assert.Equal(EventCoordinator, offer.DecidedById);
        Assert.Equal("Uzasadnienie.", offer.DecisionNote);
        Assert.Equal(Now.AddDays(1), offer.DecidedAt);
        var entry = offer.History.Last();
        Assert.Equal(action, entry.Action);
        Assert.Equal("Uzasadnienie.", entry.Note);
    }

    [Theory]
    [InlineData(OfferDecision.Reject, null)]
    [InlineData(OfferDecision.Reject, "   ")]
    [InlineData(OfferDecision.Return, null)]
    [InlineData(OfferDecision.Return, "")]
    public void RejectionAndReturnNeedJustification(OfferDecision decision, string? note)
    {
        var offer = Submitted();

        var ex = Assert.Throws<DomainException>(() => offer.Decide(decision, note, EventCoordinator, Now));

        Assert.Equal(DomainErrors.DecisionNoteRequired, ex.Code);
        Assert.Equal(OfferStatus.Submitted, offer.Status);
        Assert.Null(offer.DecidedAt);
    }

    [Fact]
    public void DecisionWithoutRecommendationIsAllowed()
    {
        var offer = Submitted();

        offer.Decide(OfferDecision.Accept, null, EventCoordinator, Now);

        Assert.Equal(OfferStatus.Accepted, offer.Status);
        Assert.Equal(OfferRecommendation.None, offer.Recommendation);
        Assert.Null(offer.DecisionNote);
    }

    [Fact]
    public void DecidedOfferCannotBeDecidedAgain()
    {
        var offer = Submitted();
        offer.Decide(OfferDecision.Reject, "Poza tematem.", EventCoordinator, Now);

        var ex = Assert.Throws<DomainException>(() => offer.Decide(OfferDecision.Accept, null, EventCoordinator, Now));

        Assert.Equal(DomainErrors.OfferNotAwaitingDecision, ex.Code);
    }

    [Fact]
    public void TooLongJustificationIsRejected()
    {
        var offer = Submitted();

        var ex = Assert.Throws<DomainException>(() =>
            offer.Decide(OfferDecision.Return, new string('x', Offer.NoteMaxLength + 1), EventCoordinator, Now));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
        Assert.Equal(OfferStatus.Submitted, offer.Status);
    }

    [Fact]
    public void ChangeAfterRecommendationIsMarked()
    {
        var offer = Submitted();
        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(1));
        Assert.False(offer.ChangedAfterRecommendation);

        offer.Update(Content() with { DurationMinutes = 60 }, Workshop, [Leader], [], Author, Now.AddHours(2));

        Assert.True(offer.ChangedAfterRecommendation);
        Assert.Equal(OfferRecommendation.Recommended, offer.Recommendation);
    }

    [Fact]
    public void SaveWithoutChangesDoesNotMarkRecommendation()
    {
        var offer = Submitted();
        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(1));

        offer.Update(Content(), Workshop, [Leader with { Id = offer.Leaders.Single().Id }], [], Author, Now.AddHours(2));

        Assert.False(offer.ChangedAfterRecommendation);
    }

    [Fact]
    public void NewRecommendationClearsChangeMark()
    {
        var offer = Submitted();
        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(1));
        offer.Update(Content() with { DurationMinutes = 60 }, Workshop, [Leader], [], Author, Now.AddHours(2));

        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(3));

        Assert.False(offer.ChangedAfterRecommendation);
    }

    [Fact]
    public void ResubmissionStartsNewRoundAndKeepsMarkedRecommendation()
    {
        var offer = Submitted();
        offer.Recommend(true, null, UnitCoordinator, Now.AddHours(1));
        offer.Decide(OfferDecision.Return, "Do uzupełnienia.", EventCoordinator, Now.AddHours(2));

        offer.Submit(Workshop, Author, Now.AddHours(3));

        Assert.Equal(OfferStatus.Submitted, offer.Status);
        Assert.Null(offer.DecidedById);
        Assert.Null(offer.DecisionNote);
        Assert.Null(offer.DecidedAt);
        Assert.Equal(OfferRecommendation.Recommended, offer.Recommendation);
        Assert.True(offer.ChangedAfterRecommendation);
        Assert.Contains(offer.History, h => h.Action == OfferHistoryAction.Returned && h.Note == "Do uzupełnienia.");
    }

    [Fact]
    public void CommentIsAddedWithoutTouchingOffer()
    {
        var offer = Submitted();
        var updatedAt = offer.UpdatedAt;

        var comment = offer.AddComment(EventCoordinator, "  Czy sala L128 jest wolna?  ", Now.AddHours(5));

        Assert.Equal("Czy sala L128 jest wolna?", comment.Content);
        Assert.Equal(EventCoordinator, comment.AuthorId);
        Assert.Same(comment, Assert.Single(offer.Comments));
        Assert.Equal(updatedAt, offer.UpdatedAt);
    }

    [Fact]
    public void DraftHasNoComments()
    {
        var ex = Assert.Throws<DomainException>(() => Draft().AddComment(Author, "Notatka", Now));

        Assert.Equal(DomainErrors.CommentsUnavailable, ex.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyCommentIsRejected(string? content)
    {
        var ex = Assert.Throws<DomainException>(() => Submitted().AddComment(Author, content, Now));

        Assert.Equal(DomainErrors.CommentRequired, ex.Code);
    }

    [Fact]
    public void RejectedOfferStillAcceptsComments()
    {
        var offer = Submitted();
        offer.Decide(OfferDecision.Reject, "Poza tematem.", EventCoordinator, Now);

        offer.AddComment(Author, "Dlaczego odrzucono?", Now.AddHours(1));

        Assert.Single(offer.Comments);
    }
}