using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class CancelAcceptedOfferTests
{
    private const string AuthorId = "author-1";
    private const string Recommender = "Opiniujący";
    private const string Decider = "Decydujący";
    private const int OfferId = 10;
    private const int EventId = 5;
    private const int UnitId = 7;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeComposer composer = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly Offer offer;

    public CancelAcceptedOfferTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Recommender, false, isScoped: true, [Permissions.RecommendOffers]));
        roles.Roles.Add(RoleAccess.Create(Decider, false, isScoped: true, [Permissions.DecideOffers]));
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        edition.AddMainEvent("Noc", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(6);
        database.Editions.Store(1, edition);
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent("d-2", 6));
        database.Scopes.Store(3, CoordinatorScope.ForMainEvent(AuthorId, EventId));
        database.Scopes.Store(4, CoordinatorScope.ForUnit("both", 1, UnitId));
        identity.Add(AuthorId);

        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, UnitId, 8, 9, "Druk 3D", "Opis.", 90, 1, 20, null, null);
        offer = Offer.Create(AuthorId, content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Now);
        offer.Submit(type, AuthorId, Now);
        offer.Decide(OfferDecision.Accept, null, "d-1", Now);
        database.Offers.Store(OfferId, offer);
    }

    private static Actor As(string userId, params string[] names) => new(userId, [BuiltInRoles.User, .. names], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private Task<Result> CancelAsync(Actor actor) =>
        new CancelAcceptedOffer(
                database, roles, identity, composer, new FakeOfferLinks(),
                new ReservationTermEmails(new ReservationEmails(identity, composer, new FakeReservationLinks())), Guard(actor), time)
            .ExecuteAsync(new OfferCancelInput(OfferId, FakeOfferRepository.CurrentVersion, "Powód.", null));

    private Task<OfferCancelPreview?> PreviewAsync(Actor actor) =>
        new GetOfferCancelPreview(database, roles, Guard(actor), time).ExecuteAsync(OfferId);

    [Fact]
    public async Task DeciderOfTheEventCancelsAndAuthorIsTold()
    {
        Assert.NotNull(await PreviewAsync(As("d-1", Decider)));
        Assert.True((await CancelAsync(As("d-1", Decider))).Succeeded);

        Assert.Equal(OfferStatus.Cancelled, offer.Status);
        Assert.Equal("Powód.", Assert.Single(composer.Requests).Quote);
    }

    [Fact]
    public async Task AuthorWhoDecidesGetsNoEmail()
    {
        Assert.True((await CancelAsync(As(AuthorId, Decider))).Succeeded);

        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task OthersCannotCancelOrAsk()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() => CancelAsync(As("both", Recommender)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => PreviewAsync(As("both", Recommender)));
        Assert.Equal(AppErrors.NotFound, (await CancelAsync(As("d-2", Decider))).Error);
        Assert.Equal(AppErrors.OutsideScope, (await CancelAsync(As("both", Recommender, Decider))).Error);
        Assert.Null(await PreviewAsync(As("both", Recommender, Decider)));
        Assert.Null(await PreviewAsync(As("d-2", Decider)));
        Assert.Equal(OfferStatus.Accepted, offer.Status);
    }
}
