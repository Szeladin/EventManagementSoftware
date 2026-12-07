using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class AcceptOffersTests
{
    private const string Decider = "Decydujący";
    private const string CoordinatorId = "d-1";
    private const int EventId = 5;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly ActivityType type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);

    public AcceptOffersTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Decider, requiresTwoFactor: false, isScoped: true, [Permissions.DecideOffers]));
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        edition.AddMainEvent("Wykłady", null, null, null, new(2030, 5, 21), new(2030, 5, 21)).WithId(6);
        edition.SetTimeWindow(TimeWindowKind.Approval, new(2030, 2, 1), new(2030, 4, 1));
        database.Editions.Store(1, edition);
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent(CoordinatorId, EventId));
        identity.Add("author-1");
    }

    private Offer Submitted(int id, string authorId = "author-1", int mainEventId = EventId)
    {
        var content = new OfferContent(mainEventId, 3, null, 8, 9, $"Oferta {id}", "Opis.", 90, 1, 20, null, null);
        var offer = Offer.Create(authorId, content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Now);
        offer.Submit(type, authorId, Now);
        return database.Offers.Store(id, offer);
    }

    private Task<Result<BulkAcceptResult>> AcceptAsync(params BulkAcceptItem[] items) =>
        new AcceptOffers(
                database, roles, new OfferDecisions(identity, new FakeComposer(), new FakeOfferLinks(), time),
                new AccessGuard(new FakeActor(new(CoordinatorId, [BuiltInRoles.User, Decider], false)), roles))
            .ExecuteAsync(items);

    private static BulkAcceptItem Item(int id, Offer offer) => new(id, offer.UpdatedAt);

    [Fact]
    public async Task EachOfferIsAcceptedAndSavedSeparately()
    {
        var first = Submitted(10);
        var second = Submitted(11);

        var result = (await AcceptAsync(Item(10, first), Item(11, second))).Value!;

        Assert.Equal((2, 0), (result.Accepted, result.Skipped.Count));
        Assert.Equal([OfferStatus.Accepted, OfferStatus.Accepted], [first.Status, second.Status]);
        Assert.Equal(2, database.Saves);
        Assert.Equal(2, database.Emails.Queued.Count);
    }

    [Fact]
    public async Task OffersThatCannotBeAcceptedAreSkippedWithReason()
    {
        var accepted = Submitted(10);
        var own = Submitted(11, authorId: CoordinatorId);
        var changed = Submitted(12);
        var outside = Submitted(13, mainEventId: 6);

        var result = (await AcceptAsync(
            Item(10, accepted), Item(11, own), new BulkAcceptItem(12, changed.UpdatedAt.AddMinutes(-5)), Item(13, outside))).Value!;

        Assert.Equal(1, result.Accepted);
        Assert.Equal(
            [(11, DomainErrors.OwnOffer), (12, AppErrors.Concurrency), (13, AppErrors.NotFound)],
            result.Skipped.Select(s => (s.Id, s.Reason)));
        Assert.Equal(OfferStatus.Submitted, changed.Status);
    }

    [Fact]
    public async Task MoreThanHundredOffersAreRejectedAtOnce()
    {
        var items = Enumerable.Range(1, AcceptOffers.MaxItems + 1).Select(i => new BulkAcceptItem(i, Now)).ToArray();

        Assert.Equal(AppErrors.TooManySelected, (await AcceptAsync(items)).Error);
        Assert.Equal(0, database.Saves);
    }
}