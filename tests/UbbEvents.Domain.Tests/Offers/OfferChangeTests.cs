using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Offers;

public class OfferChangeTests
{
    private const string Author = "author-1";
    private const string Coordinator = "coordinator-event";
    private static readonly DateTimeOffset Now = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = Now.AddDays(3);
    private static readonly ActivityType Workshop =
        (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);

    private static OfferContent Content() => new(
        MainEventId: 1,
        ActivityTypeId: 0,
        UnitId: 7,
        ScienceFieldId: 2,
        TargetGroupId: 3,
        Title: "Drukowanie 3D",
        Description: "Projekt i wydruk prostego elementu.",
        DurationMinutes: 60,
        Repetitions: 2,
        MaxParticipants: 20,
        PreferredLocationId: null,
        MaterialsNote: null);

    private static Offer Accepted()
    {
        var offer = Offer.Create(
            Author, Content(), Workshop, [new OfferLeaderData(null, "Anna", "Nowak", "anna.nowak@example.com")],
            [new OfferEquipmentData(4, 1)], Now);
        offer.Submit(Workshop, Author, Now);
        offer.Decide(OfferDecision.Accept, null, Coordinator, Now);
        var id = 11;
        foreach (var leader in offer.Leaders)
        {
            TestSetter.Id(leader, id++);
        }

        return offer;
    }

    private static List<OfferLeaderData> Leaders(Offer offer) =>
        [.. offer.Leaders.Select(l => new OfferLeaderData(l.Id, l.FirstName, l.LastName, l.Email))];

    private static List<OfferEquipmentData> Equipment(Offer offer) =>
        [.. offer.Equipment.Select(e => new OfferEquipmentData(e.EquipmentTypeId, e.Quantity))];

    private static OfferRevision Revise(
        Offer offer, OfferContent content, List<OfferLeaderData>? leaders = null, List<OfferEquipmentData>? equipment = null,
        OfferChange? pending = null) =>
        offer.Revise(content, Workshop, leaders ?? Leaders(offer), equipment ?? Equipment(offer), pending, Author, Later);

    [Fact]
    public void DescriptionFieldAndGroupNeedApprovalToo()
    {
        var offer = Accepted();

        var revision = Revise(offer, Content() with { Description = "  Nowy opis zajęć. ", ScienceFieldId = 9, TargetGroupId = 5 });

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revision.Outcome);
        Assert.Equal(["Description", "ScienceFieldId", "TargetGroupId"], revision.ProposedFields);
        Assert.Equal(("Projekt i wydruk prostego elementu.", 2, 3), (offer.Description, offer.ScienceFieldId, offer.TargetGroupId));
        Assert.DoesNotContain(offer.History, h => h.Action == OfferHistoryAction.Updated);

        offer.ApplyChange(revision.Proposed!, null, Coordinator, Later);

        Assert.Equal(("Nowy opis zajęć.", 9, 5), (offer.Description, offer.ScienceFieldId, offer.TargetGroupId));
        Assert.Empty(offer.ChangedFields(revision.Proposed!));
    }

    [Fact]
    public void RequestMadeBeforeTheRuleChangedKeepsDescriptionFieldAndGroup()
    {
        var offer = Accepted();
        var full = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;
        var older = full with { Description = null, ScienceFieldId = null, TargetGroupId = null };

        Assert.Equal(["DurationMinutes"], offer.ChangedFields(older));
        Assert.Equal(OfferRevisionOutcome.NoChanges, Revise(offer, Content() with { DurationMinutes = 90 }, pending: older).Outcome);

        offer.ApplyChange(older, null, Coordinator, Later);

        Assert.Equal(
            (90, "Projekt i wydruk prostego elementu.", 2, 3),
            (offer.DurationMinutes, offer.Description, offer.ScienceFieldId, offer.TargetGroupId));
    }

    [Theory]
    [InlineData("Inny opis.", 2, 3)]
    [InlineData("Projekt i wydruk prostego elementu.", 8, 3)]
    [InlineData("Projekt i wydruk prostego elementu.", 2, 8)]
    public void PendingRequestIsReplacedWhenAnyOfThemDiffers(string description, int field, int group)
    {
        var offer = Accepted();
        var pending = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed;

        var revision = Revise(
            offer, Content() with { DurationMinutes = 90, Description = description, ScienceFieldId = field, TargetGroupId = group },
            pending: pending);

        Assert.Equal(OfferRevisionOutcome.ChangeUpdated, revision.Outcome);
    }

    [Fact]
    public void DescriptionFieldAndGroupCannotBeRemoved()
    {
        var offer = Accepted();

        foreach (var content in new[]
        {
            Content() with { Description = "  " }, Content() with { ScienceFieldId = null }, Content() with { TargetGroupId = null },
        })
        {
            Assert.Equal(DomainErrors.OfferIncomplete, Assert.Throws<DomainException>(() => Revise(offer, content)).Code);
        }
    }

    [Fact]
    public void SignificantChangeBecomesRequestAndKeepsAcceptedVersion()
    {
        var offer = Accepted();

        var revision = Revise(offer, Content() with { Title = "  Druk 3D dla klas  ", DurationMinutes = 90, MaxParticipants = 15 });

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revision.Outcome);
        Assert.Equal(["Title", "DurationMinutes", "MaxParticipants"], revision.ProposedFields);
        Assert.Equal("Druk 3D dla klas", revision.Proposed!.Title);
        Assert.Equal("Drukowanie 3D", offer.Title);
        Assert.Equal(60, offer.DurationMinutes);
        Assert.Equal(20, offer.MaxParticipants);
        Assert.Equal(OfferStatus.Accepted, offer.Status);
        Assert.Equal(OfferHistoryAction.ChangeRequested, offer.History.Last().Action);
    }

    [Fact]
    public void MainEventUnitAndActivityTypeAreLockedAfterAcceptance()
    {
        var offer = Accepted();

        var mainEvent = Assert.Throws<DomainException>(() => Revise(offer, Content() with { MainEventId = 2 }));
        var type = Assert.Throws<DomainException>(() => Revise(offer, Content() with { ActivityTypeId = 9 }));
        var unit = Assert.Throws<DomainException>(() => Revise(offer, Content() with { UnitId = 8 }));
        var noUnit = Assert.Throws<DomainException>(() => Revise(offer, Content() with { UnitId = null }));

        Assert.Equal(DomainErrors.OfferFieldLocked, mainEvent.Code);
        Assert.Equal(DomainErrors.OfferFieldLocked, type.Code);
        Assert.Equal(DomainErrors.OfferFieldLocked, unit.Code);
        Assert.Equal(DomainErrors.OfferFieldLocked, noUnit.Code);
        Assert.Equal(7, offer.UnitId);
        Assert.Equal(1, offer.MainEventId);
    }

    [Fact]
    public void UnchangedFormLeavesOfferUntouched()
    {
        var offer = Accepted();
        var entries = offer.History.Count;

        var revision = Revise(offer, Content());

        Assert.Equal(OfferRevisionOutcome.NoChanges, revision.Outcome);
        Assert.Equal(Now, offer.UpdatedAt);
        Assert.Equal(entries, offer.History.Count);
    }

    [Fact]
    public void EditingPendingRequestReplacesItOnlyWhenItDiffers()
    {
        var offer = Accepted();
        var pending = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed;

        var same = Revise(offer, Content() with { DurationMinutes = 90 }, pending: pending);
        var different = Revise(offer, Content() with { DurationMinutes = 120 }, pending: pending);

        Assert.Equal(OfferRevisionOutcome.NoChanges, same.Outcome);
        Assert.Equal(OfferRevisionOutcome.ChangeUpdated, different.Outcome);
        Assert.Equal(120, different.Proposed!.DurationMinutes);
        Assert.Equal(60, offer.DurationMinutes);
    }

    [Fact]
    public void ReturningToAcceptedVersionWithdrawsPendingRequest()
    {
        var offer = Accepted();
        var pending = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed;

        var revision = Revise(offer, Content(), pending: pending);

        Assert.Equal(OfferRevisionOutcome.ChangeWithdrawn, revision.Outcome);
        Assert.Null(revision.Proposed);
        Assert.Equal(OfferHistoryAction.ChangeWithdrawn, offer.History.Last().Action);
    }

    [Theory]
    [InlineData("Anna", "Nowak-Kowalska")]
    [InlineData("Hanna", "Nowak")]
    public void LeaderNameCorrectionNeedsApproval(string firstName, string lastName)
    {
        var offer = Accepted();
        var leader = Leaders(offer)[0];

        var revision = Revise(offer, Content(), leaders: [leader with { FirstName = firstName, LastName = lastName }]);

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revision.Outcome);
        Assert.Equal(["Leaders"], revision.ProposedFields);
        Assert.Equal(("Anna", "Nowak"), (offer.Leaders.Single().FirstName, offer.Leaders.Single().LastName));

        offer.ApplyChange(revision.Proposed!, null, Coordinator, Later);
        Assert.Equal((firstName, lastName), (offer.Leaders.Single().FirstName, offer.Leaders.Single().LastName));
    }

    [Fact]
    public void NewLeaderEmailNeedsApproval()
    {
        var offer = Accepted();
        var leader = Leaders(offer)[0];

        var revision = Revise(offer, Content(), leaders: [leader with { Email = "a.nowak@example.com" }]);

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revision.Outcome);
        Assert.Equal(["Leaders"], revision.ProposedFields);
        Assert.Equal("anna.nowak@example.com", offer.Leaders.Single().Email);
    }

    [Fact]
    public void AddedLeaderAndEquipmentNeedApproval()
    {
        var offer = Accepted();
        List<OfferLeaderData> leaders = [.. Leaders(offer), new OfferLeaderData(null, "Jan", "Kowalski", "jan.kowalski@example.com")];

        var revision = Revise(offer, Content(), leaders, [new OfferEquipmentData(4, 2)]);

        Assert.Equal(["Leaders", "Equipment"], revision.ProposedFields);
        Assert.Single(offer.Leaders);
        Assert.Equal(1, offer.Equipment.Single().Quantity);
    }

    [Fact]
    public void LeaderEmailCaseDoesNotCountAsChange()
    {
        var offer = Accepted();
        var leader = Leaders(offer)[0];

        var revision = Revise(offer, Content(), leaders: [leader with { Email = "Anna.Nowak@Example.com" }]);

        Assert.Empty(revision.ProposedFields);
    }

    [Fact]
    public void OnlyAcceptedOrScheduledOfferCanBeRevised()
    {
        var offer = Offer.Create(Author, Content(), Workshop, [new OfferLeaderData(null, "Anna", "Nowak", "a@example.com")], [], Now);
        offer.Submit(Workshop, Author, Now);

        var error = Assert.Throws<DomainException>(() => Revise(offer, Content() with { Title = "Inny" }));

        Assert.Equal(DomainErrors.OfferNotEditable, error.Code);
    }

    [Fact]
    public void InvalidProposalChangesNothing()
    {
        var offer = Accepted();

        var incomplete = Assert.Throws<DomainException>(
            () => Revise(offer, Content() with { Description = "Zmieniony opis.", DurationMinutes = null }));
        var outOfRange = Assert.Throws<DomainException>(
            () => Revise(offer, Content() with { Description = "Zmieniony opis.", MaxParticipants = 0 }));
        var noLeaders = Assert.Throws<DomainException>(() => Revise(offer, Content(), leaders: []));

        Assert.Equal(DomainErrors.OfferIncomplete, incomplete.Code);
        Assert.Equal(DomainErrors.ValueOutOfRange, outOfRange.Code);
        Assert.Equal(DomainErrors.OfferIncomplete, noLeaders.Code);
        Assert.Equal("Projekt i wydruk prostego elementu.", offer.Description);
    }

    [Fact]
    public void ApprovedChangeReplacesAcceptedData()
    {
        var offer = Accepted();
        List<OfferLeaderData> leaders = [.. Leaders(offer), new OfferLeaderData(null, "Jan", "Kowalski", "jan.kowalski@example.com")];
        var change = Revise(offer, Content() with { Title = "Druk 3D", DurationMinutes = 90 }, leaders, []).Proposed!;

        var fields = offer.ApplyChange(change, "  Zgoda.  ", Coordinator, Later.AddHours(1));

        Assert.Equal(["Title", "DurationMinutes", "Leaders", "Equipment"], fields);
        Assert.Equal("Druk 3D", offer.Title);
        Assert.Equal(90, offer.DurationMinutes);
        Assert.Equal(2, offer.Leaders.Count);
        Assert.Empty(offer.Equipment);
        Assert.Empty(offer.ChangedFields(change));
        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.ChangeAccepted, entry.Action);
        Assert.Equal("Zgoda.", entry.Note);
    }

    [Fact]
    public void RejectedChangeKeepsAcceptedData()
    {
        var offer = Accepted();
        Revise(offer, Content() with { DurationMinutes = 90 });

        offer.RejectChange("Sala jest zajęta.", Coordinator, Later.AddHours(1));

        Assert.Equal(60, offer.DurationMinutes);
        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.ChangeRejected, entry.Action);
        Assert.Equal("Sala jest zajęta.", entry.Note);
    }

    [Fact]
    public void AuthorDecidesOwnChangeOnlyWhenAllowed()
    {
        var offer = Accepted();
        var change = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;

        offer.RejectChange(null, Author, Later, ownAllowed: true);
        Assert.Equal(60, offer.DurationMinutes);

        offer.ApplyChange(change, null, Author, Later, ownAllowed: true);
        Assert.Equal(90, offer.DurationMinutes);
        Assert.Equal([true, true], offer.History.TakeLast(2).Select(h => h.IsReview));
    }

    [Fact]
    public void AuthorCannotDecideOwnChange()
    {
        var offer = Accepted();
        var change = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;

        var accept = Assert.Throws<DomainException>(() => offer.ApplyChange(change, null, Author, Later));
        var reject = Assert.Throws<DomainException>(() => offer.RejectChange(null, Author, Later));

        Assert.Equal(DomainErrors.OwnOffer, accept.Code);
        Assert.Equal(DomainErrors.OwnOffer, reject.Code);
        Assert.Equal(60, offer.DurationMinutes);
    }

    [Fact]
    public void TooLongNoteLeavesOfferUnchanged()
    {
        var offer = Accepted();
        var change = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;
        var entries = offer.History.Count;

        var error = Assert.Throws<DomainException>(
            () => offer.ApplyChange(change, new string('a', Offer.NoteMaxLength + 1), Coordinator, Later));

        Assert.Equal(DomainErrors.TextTooLong, error.Code);
        Assert.Equal(60, offer.DurationMinutes);
        Assert.Equal(entries, offer.History.Count);
    }

    [Fact]
    public void RequestKeepsProposedValuesUntilDecision()
    {
        var offer = Accepted();
        var change = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;

        var request = OfferChangeRequest.Create(5, Author, change, Later);
        request.Decide(accept: true, " OK ", Coordinator, Later.AddHours(2));

        Assert.True(request.Proposed.SameAs(change));
        Assert.Equal(OfferChangeStatus.Accepted, request.Status);
        Assert.Equal("OK", request.DecisionNote);
        Assert.Equal(Coordinator, request.DecidedById);
    }

    [Fact]
    public void DecidedOrWithdrawnRequestCannotChangeAgain()
    {
        var offer = Accepted();
        var change = Revise(offer, Content() with { DurationMinutes = 90 }).Proposed!;
        var decided = OfferChangeRequest.Create(5, Author, change, Later);
        decided.Decide(accept: false, null, Coordinator, Later);
        var withdrawn = OfferChangeRequest.Create(5, Author, change, Later);
        withdrawn.Withdraw(Later);

        var again = Assert.Throws<DomainException>(() => decided.Decide(accept: true, null, Coordinator, Later));
        var replace = Assert.Throws<DomainException>(() => withdrawn.Replace(change, Later));

        Assert.Equal(DomainErrors.ChangeNotPending, again.Code);
        Assert.Equal(DomainErrors.ChangeNotPending, replace.Code);
        Assert.Equal(OfferChangeStatus.Rejected, decided.Status);
    }
}