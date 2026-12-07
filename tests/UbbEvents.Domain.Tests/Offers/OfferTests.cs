using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Offers;

public class OfferTests
{
    private const string Author = "author-1";
    private static readonly DateTimeOffset Now = new(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly OfferLeaderData Leader = new(null, "Anna", "Nowak", "anna.nowak@example.com");

    private static ActivityType Workshop() =>
        (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", "Workshop", 10);

    private static ActivityType Stand()
    {
        var type = Workshop();
        type.SetFormSections(hasSchedule: false, hasParticipantLimit: false);
        return type;
    }

    private static OfferContent Complete() => new(
        MainEventId: 1,
        ActivityTypeId: 0,
        UnitId: null,
        ScienceFieldId: 2,
        TargetGroupId: 3,
        Title: "Drukowanie 3D",
        Description: "Projekt i wydruk prostego elementu.",
        DurationMinutes: 90,
        Repetitions: 3,
        MaxParticipants: 25,
        PreferredLocationId: null,
        MaterialsNote: null);

    private static Offer NewDraft(OfferContent? content = null, ActivityType? type = null, bool withLeader = true)
    {
        content ??= Complete();
        type ??= content.ActivityTypeId is null ? null : Workshop();
        return Offer.Create(Author, content, type, withLeader ? [Leader] : [], [], Now);
    }

    [Fact]
    public void CreateStartsAsDraftWithHistoryEntry()
    {
        var offer = NewDraft(Complete() with { Title = "  Drukowanie 3D  " });

        Assert.Equal(OfferStatus.Draft, offer.Status);
        Assert.Equal("Drukowanie 3D", offer.Title);
        Assert.Equal(Author, offer.AuthorId);
        Assert.Null(offer.SubmittedAt);
        var entry = Assert.Single(offer.History);
        Assert.Equal(OfferHistoryAction.Created, entry.Action);
    }

    [Fact]
    public void CreateRequiresTitle()
    {
        var ex = Assert.Throws<DomainException>(() => NewDraft(Complete() with { Title = " " }));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void CreateAllowsDraftWithTitleOnly()
    {
        var content = new OfferContent(1, null, null, null, null, "Pomysł", null, null, null, null, null, null);

        var offer = Offer.Create(Author, content, null, [], [], Now);

        Assert.Equal(OfferStatus.Draft, offer.Status);
        Assert.Empty(offer.Leaders);
    }

    [Theory]
    [InlineData(Offer.MinDurationMinutes - 1, 1, 10)]
    [InlineData(Offer.MaxDurationMinutes + 1, 1, 10)]
    [InlineData(60, 0, 10)]
    [InlineData(60, Offer.MaxRepetitions + 1, 10)]
    [InlineData(60, 1, 0)]
    [InlineData(60, 1, Offer.MaxParticipantsLimit + 1)]
    public void CreateRejectsNumbersOutOfRange(int duration, int repetitions, int maxParticipants)
    {
        var content = Complete() with
        {
            DurationMinutes = duration,
            Repetitions = repetitions,
            MaxParticipants = maxParticipants,
        };

        var ex = Assert.Throws<DomainException>(() => NewDraft(content));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void CreateClearsSectionsDisabledForActivityType()
    {
        var offer = NewDraft(type: Stand());

        Assert.Null(offer.DurationMinutes);
        Assert.Null(offer.Repetitions);
        Assert.Null(offer.MaxParticipants);
    }

    [Fact]
    public void SubmitSetsStatusDateAndHistory()
    {
        var offer = NewDraft();

        offer.Submit(Workshop(), Author, Now.AddHours(1));

        Assert.Equal(OfferStatus.Submitted, offer.Status);
        Assert.Equal(Now.AddHours(1), offer.SubmittedAt);
        Assert.Equal(OfferHistoryAction.Submitted, offer.History.Last().Action);
    }

    [Fact]
    public void SubmitRequiresLeader()
    {
        var offer = NewDraft(withLeader: false);

        var ex = Assert.Throws<DomainException>(() => offer.Submit(Workshop(), Author, Now));

        Assert.Equal(DomainErrors.OfferIncomplete, ex.Code);
        Assert.Equal(OfferStatus.Draft, offer.Status);
    }

    [Fact]
    public void SubmitRequiresActivityType()
    {
        var offer = NewDraft(Complete() with { ActivityTypeId = null });

        var ex = Assert.Throws<DomainException>(() => offer.Submit(null, Author, Now));

        Assert.Equal(DomainErrors.OfferIncomplete, ex.Code);
    }

    [Fact]
    public void SubmitRequiresDescriptionFieldAndTargetGroup()
    {
        var type = Workshop();
        var missing = new[]
        {
            Complete() with { Description = null },
            Complete() with { ScienceFieldId = null },
            Complete() with { TargetGroupId = null },
            Complete() with { DurationMinutes = null },
            Complete() with { Repetitions = null },
            Complete() with { MaxParticipants = null },
        };

        foreach (var content in missing)
        {
            var offer = NewDraft(content, type);

            var ex = Assert.Throws<DomainException>(() => offer.Submit(type, Author, Now));

            Assert.Equal(DomainErrors.OfferIncomplete, ex.Code);
        }
    }

    [Fact]
    public void SubmitSkipsFieldsOfDisabledSections()
    {
        var type = Stand();
        var content = Complete() with { DurationMinutes = null, Repetitions = null, MaxParticipants = null };
        var offer = NewDraft(content, type);

        offer.Submit(type, Author, Now);

        Assert.Equal(OfferStatus.Submitted, offer.Status);
    }

    [Fact]
    public void SubmitTwiceIsRejected()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);

        var ex = Assert.Throws<DomainException>(() => offer.Submit(type, Author, Now));

        Assert.Equal(DomainErrors.OfferNotEditable, ex.Code);
    }

    [Fact]
    public void UpdateOfDraftAddsNoHistory()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);

        offer.Update(Complete() with { Title = "Nowy tytuł" }, type, [Leader], [], Author, Now);

        Assert.Equal("Nowy tytuł", offer.Title);
        Assert.Single(offer.History);
    }

    [Fact]
    public void UpdateOfSubmittedOfferRecordsChangedFields()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);
        var leader = new OfferLeaderData(0, Leader.FirstName, Leader.LastName, Leader.Email);

        offer.Update(
            Complete() with { Title = "Nowy tytuł", Repetitions = 4 }, type, [leader],
            [new OfferEquipmentData(5, 2)], Author, Now.AddDays(1));

        var entry = offer.History.Last();
        Assert.Equal(OfferHistoryAction.Updated, entry.Action);
        Assert.Equal(["Title", "Repetitions", "Equipment"], entry.ChangedFields);
    }

    [Fact]
    public void UpdateWithoutChangesAddsNoHistory()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);
        var leader = new OfferLeaderData(0, Leader.FirstName, Leader.LastName, Leader.Email);

        offer.Update(Complete(), type, [leader], [], Author, Now.AddDays(1));

        Assert.Equal(2, offer.History.Count);
    }

    [Fact]
    public void UpdateOfSubmittedOfferMustStayComplete()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);

        var ex = Assert.Throws<DomainException>(() => offer.Update(Complete(), type, [], [], Author, Now));

        Assert.Equal(DomainErrors.OfferIncomplete, ex.Code);
    }

    [Fact]
    public void UpdateOfCancelledOfferIsRejected()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);
        offer.Cancel(Author, Now);

        var ex = Assert.Throws<DomainException>(() => offer.Update(Complete(), type, [Leader], [], Author, Now));

        Assert.Equal(DomainErrors.OfferNotEditable, ex.Code);
    }

    [Fact]
    public void UpdateReplacesLeadersAndEquipment()
    {
        var type = Workshop();
        var offer = Offer.Create(Author, Complete(), type, [Leader], [new OfferEquipmentData(1, 1), new OfferEquipmentData(2, 3)], Now);
        var other = new OfferLeaderData(null, "Jan", "Kowalski", "jan.kowalski@example.com");

        offer.Update(Complete(), type, [other], [new OfferEquipmentData(2, 5)], Author, Now);

        var leader = Assert.Single(offer.Leaders);
        Assert.Equal("Kowalski", leader.LastName);
        var item = Assert.Single(offer.Equipment);
        Assert.Equal(2, item.EquipmentTypeId);
        Assert.Equal(5, item.Quantity);
    }

    [Theory]
    [InlineData("anna")]
    [InlineData("anna@")]
    [InlineData("@example.com")]
    [InlineData("anna nowak@example.com")]
    public void LeaderRequiresValidEmail(string email)
    {
        var leader = Leader with { Email = email };

        var ex = Assert.Throws<DomainException>(() => Offer.Create(Author, Complete(), Workshop(), [leader], [], Now));

        Assert.Equal(DomainErrors.EmailInvalid, ex.Code);
    }

    [Theory]
    [InlineData("anna@example.com")]
    [InlineData(" ANNA@example.com ")]
    public void EachLeaderNeedsADifferentEmail(string second)
    {
        IReadOnlyList<OfferLeaderData> leaders = [new(null, "Anna", "Nowak", "anna@example.com"), new(null, "Ewa", "Nowak", second)];

        var ex = Assert.Throws<DomainException>(() => Offer.Create(Author, Complete(), Workshop(), leaders, [], Now));

        Assert.Equal(DomainErrors.LeaderEmailDuplicate, ex.Code);
    }

    [Fact]
    public void LeadersAreLimited()
    {
        var leaders = Enumerable.Repeat(Leader, Offer.MaxLeaders + 1).ToList();

        var ex = Assert.Throws<DomainException>(() => Offer.Create(Author, Complete(), Workshop(), leaders, [], Now));

        Assert.Equal(DomainErrors.TooManyLeaders, ex.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(OfferEquipment.MaxQuantity + 1)]
    public void EquipmentQuantityMustBeInRange(int quantity)
    {
        var ex = Assert.Throws<DomainException>(() =>
            Offer.Create(Author, Complete(), Workshop(), [Leader], [new OfferEquipmentData(1, quantity)], Now));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void CancelOfDraftIsRejected()
    {
        var offer = NewDraft();

        var ex = Assert.Throws<DomainException>(() => offer.Cancel(Author, Now));

        Assert.Equal(DomainErrors.OfferNotCancellable, ex.Code);
    }

    [Fact]
    public void CancelOfSubmittedOfferSetsCancelled()
    {
        var type = Workshop();
        var offer = NewDraft(type: type);
        offer.Submit(type, Author, Now);

        offer.Cancel(Author, Now.AddDays(2));

        Assert.Equal(OfferStatus.Cancelled, offer.Status);
        Assert.False(offer.CanWithdraw);
        Assert.Equal(OfferHistoryAction.Cancelled, offer.History.Last().Action);
    }
}