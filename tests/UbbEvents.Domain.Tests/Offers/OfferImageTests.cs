using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Offers;

public class OfferImageTests
{
    private const string Author = "author-1";
    private const string Coordinator = "coordinator-event";
    private static readonly DateTimeOffset Now = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid First = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Second = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly ActivityType Workshop =
        (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);

    private static readonly List<OfferLeaderData> Leaders = [new(null, "Anna", "Nowak", "anna.nowak@example.com")];

    private static OfferContent Content(Guid? imageId) => new(
        1, 0, 7, 2, 3, "Drukowanie 3D", "Opis zajęć.", 60, 2, 20, null, null, imageId);

    private static Offer Submitted(Guid? imageId)
    {
        var offer = Offer.Create(Author, Content(imageId), Workshop, Leaders, [], Now);
        offer.Submit(Workshop, Author, Now);
        return offer;
    }

    private static Offer Accepted(Guid? imageId)
    {
        var offer = Submitted(imageId);
        offer.Decide(OfferDecision.Accept, null, Coordinator, Now);
        foreach (var leader in offer.Leaders)
        {
            TestSetter.Id(leader, 11);
        }

        return offer;
    }

    private static List<OfferLeaderData> Current(Offer offer) =>
        [.. offer.Leaders.Select(l => new OfferLeaderData(l.Id, l.FirstName, l.LastName, l.Email))];

    [Fact]
    public void EditableOfferChangesImageDirectlyAndRecordsIt()
    {
        var offer = Submitted(First);

        offer.Update(Content(Second), Workshop, Leaders, [], Author, Now.AddHours(1));

        Assert.Equal(Second, offer.ImageId);
        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.Updated, entry.Action);
        Assert.Contains("ImageId", entry.ChangedFields!);
    }

    [Fact]
    public void ImageOfAcceptedOfferChangesThroughProposal()
    {
        var offer = Accepted(First);

        var revision = offer.Revise(Content(Second), Workshop, Current(offer), [], null, Author, Now.AddHours(1));

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, revision.Outcome);
        Assert.Equal(["ImageId"], revision.ProposedFields);
        Assert.Equal(Second, revision.Proposed!.ImageId);
        Assert.Equal(First, offer.ImageId);
    }

    [Fact]
    public void RemovingImageOfAcceptedOfferIsAlsoProposal()
    {
        var offer = Accepted(First);

        var revision = offer.Revise(Content(null), Workshop, Current(offer), [], null, Author, Now.AddHours(1));

        Assert.Equal(["ImageId"], revision.ProposedFields);
        Assert.Null(revision.Proposed!.ImageId);
        Assert.Equal(First, offer.ImageId);
    }

    [Fact]
    public void AcceptedProposalSwapsImage()
    {
        var offer = Accepted(First);
        var change = offer.Revise(Content(Second), Workshop, Current(offer), [], null, Author, Now.AddHours(1)).Proposed!;

        var fields = offer.ApplyChange(change, null, Coordinator, Now.AddHours(2));

        Assert.Equal(["ImageId"], fields);
        Assert.Equal(Second, offer.ImageId);
    }

    [Fact]
    public void ProposalSavedBeforeImagesExistedKeepsCurrentImage()
    {
        var offer = Accepted(null);
        var change = new OfferChange("Drukowanie 3D", 60, 2, 20, null, null, Current(offer), []);

        Assert.Empty(offer.ChangedFields(change));
    }

    [Fact]
    public void CoordinatorRemovesImageWithReason()
    {
        var offer = Accepted(First);

        Assert.Equal(DomainErrors.NameRequired, Assert.Throws<DomainException>(() => offer.RemoveImage(" ", Coordinator, Now)).Code);

        var removed = offer.RemoveImage("  Na zdjęciu są dzieci bez zgody rodziców.  ", Coordinator, Now.AddHours(1));

        Assert.Equal(First, removed);
        Assert.Null(offer.ImageId);
        Assert.Equal(OfferStatus.Accepted, offer.Status);
        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.ImageRemoved, entry.Action);
        Assert.Equal("Na zdjęciu są dzieci bez zgody rodziców.", entry.Note);
        Assert.Equal(DomainErrors.OfferHasNoImage, Assert.Throws<DomainException>(() => offer.RemoveImage("x", Coordinator, Now)).Code);
    }
}