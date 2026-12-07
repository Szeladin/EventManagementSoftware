using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class OfferRevisionTests
{
    private const string AuthorId = "author-1";
    private const int OfferId = 10;
    private const int EventId = 5;
    private const int TypeId = 3;
    private const int FieldId = 8;
    private const int GroupId = 9;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly ActivityType type;

    public OfferRevisionTests()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        database.Editions.Store(1, edition);
        type = (ActivityType)database.Dictionaries.Store(DictionaryKind.ActivityType, TypeId, "Warsztat").WithId(TypeId);
        database.Dictionaries.Store(DictionaryKind.ScienceField, FieldId, "Informatyka").WithId(FieldId);
        database.Dictionaries.Store(DictionaryKind.TargetGroup, GroupId, "Uczniowie").WithId(GroupId);
    }

    private static OfferContent Content(string title = "Drukowanie 3D", string description = "Projekt i wydruk.") =>
        new(EventId, TypeId, null, FieldId, GroupId, title, description, 90, 2, 20, null, null);

    private static IReadOnlyList<OfferLeaderData> Leaders => [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")];

    private static OfferInput Input(OfferContent content) => new(OfferId, FakeOfferRepository.CurrentVersion, content, Leaders, []);

    private Offer StoreOffer(bool accepted = true)
    {
        var offer = Offer.Create(AuthorId, Content(), type, Leaders, [], Now);
        if (accepted)
        {
            offer.Submit(type, AuthorId, Now);
            offer.Decide(OfferDecision.Accept, null, "coordinator-1", Now);
        }

        return database.Offers.Store(OfferId, offer);
    }

    private OfferChangeRequest StorePending()
    {
        var change = new OfferChange("Nowy tytuł", 90, 2, 20, null, null, Leaders, []);
        return database.Offers.Pending[OfferId] = OfferChangeRequest.Create(OfferId, AuthorId, change, Now);
    }

    private Task<Result<OfferRevisionOutcome>> ReviseAsync(OfferInput input) =>
        new ReviseOffer(database, Access.As(AuthorId), time).ExecuteAsync(input);

    private Task<Result> WithdrawAsync() => new WithdrawOfferChange(database, Access.As(AuthorId), time).ExecuteAsync(OfferId);

    [Fact]
    public async Task NewTitleBecomesAChangeRequest()
    {
        var offer = StoreOffer();

        var result = await ReviseAsync(Input(Content("Nowy tytuł")));

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, result.Value);
        Assert.Equal("Nowy tytuł", Assert.Single(database.Offers.AddedChanges).Proposed.Title);
        Assert.Equal("Drukowanie 3D", offer.Title);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task DescriptionBecomesAChangeRequest()
    {
        var offer = StoreOffer();

        var result = await ReviseAsync(Input(Content(description: "Nowy opis.")));

        Assert.Equal(OfferRevisionOutcome.ChangeRequested, result.Value);
        Assert.Equal("Nowy opis.", Assert.Single(database.Offers.AddedChanges).Proposed.Description);
        Assert.Equal("Projekt i wydruk.", offer.Description);
    }

    [Fact]
    public async Task AcceptedValuesWithdrawThePendingChange()
    {
        StoreOffer();
        var pending = StorePending();

        var result = await ReviseAsync(Input(Content()));

        Assert.Equal(OfferRevisionOutcome.ChangeWithdrawn, result.Value);
        Assert.Equal(OfferChangeStatus.Withdrawn, pending.Status);
    }

    [Fact]
    public async Task UnchangedOfferIsNotSaved()
    {
        StoreOffer();

        var result = await ReviseAsync(Input(Content()));

        Assert.Equal(OfferRevisionOutcome.NoChanges, result.Value);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EndedEventRejectsRevision()
    {
        StoreOffer();
        time.SetUtcNow(new DateTimeOffset(2030, 5, 23, 10, 0, 0, TimeSpan.Zero));

        var result = await ReviseAsync(Input(Content("Nowy tytuł")));

        Assert.Equal(AppErrors.OfferEventEnded, result.Error);
    }

    [Fact]
    public async Task DraftIsNotRevised()
    {
        StoreOffer(accepted: false);

        var result = await ReviseAsync(Input(Content("Nowy tytuł")));

        Assert.Equal(DomainErrors.OfferNotEditable, result.Error);
    }

    [Fact]
    public async Task PendingChangeIsWithdrawnWithHistory()
    {
        var offer = StoreOffer();
        Assert.Equal(AppErrors.NotFound, (await WithdrawAsync()).Error);
        var pending = StorePending();

        var result = await WithdrawAsync();

        Assert.True(result.Succeeded);
        Assert.Equal(OfferChangeStatus.Withdrawn, pending.Status);
        Assert.Equal(OfferHistoryAction.ChangeWithdrawn, offer.History.Last().Action);
    }
}