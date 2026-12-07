using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class ReviewDecisionTests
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
    private readonly CapturingComposer composer = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly Edition edition;
    private readonly Offer offer;

    public ReviewDecisionTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Recommender, requiresTwoFactor: false, isScoped: true, [Permissions.RecommendOffers]));
        roles.Roles.Add(RoleAccess.Create(Decider, requiresTwoFactor: false, isScoped: true, [Permissions.DecideOffers]));

        edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.Approval, new(2030, 2, 1), new(2030, 4, 1));
        database.Editions.Store(1, edition);

        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, UnitId, 8, 9, "Druk 3D", "Opis.", 90, 1, 20, null, null);
        offer = Offer.Create(AuthorId, content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Now);
        offer.Submit(type, AuthorId, Now);
        database.Offers.Store(OfferId, offer);
        identity.Add(AuthorId);
    }

    private static Actor As(string userId, string role) => new(userId, [BuiltInRoles.User, role], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private Task<Result> RecommendAsync(Actor actor, bool positive = true) =>
        new RecommendOffer(database, roles, Guard(actor), time)
            .ExecuteAsync(new RecommendationInput(OfferId, FakeOfferRepository.CurrentVersion, positive, "Polecam."));

    private Task<Result> DecideAsync(Actor actor, OfferDecision decision, string? version = FakeOfferRepository.CurrentVersion) =>
        new DecideOffer(database, roles, new OfferDecisions(identity, composer, new FakeOfferLinks(), time), Guard(actor))
            .ExecuteAsync(new DecisionInput(OfferId, version, decision, "Uzupełnij opis."));

    private int scopes;

    private void Scope(CoordinatorScope scope) => database.Scopes.Store(++scopes, scope);

    [Fact]
    public async Task RecommenderOfTheUnitRecommends()
    {
        Scope(CoordinatorScope.ForUnit("r-1", 1, UnitId));

        var result = await RecommendAsync(As("r-1", Recommender));

        Assert.True(result.Succeeded);
        Assert.Equal((OfferRecommendation.Recommended, "r-1"), (offer.Recommendation, offer.RecommendedById));
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task RecommendationOutsideTheUnitIsRejected()
    {
        Scope(CoordinatorScope.ForUnit("r-1", 1, 99));
        Scope(CoordinatorScope.ForMainEvent("r-1", EventId));
        roles.Roles.Add(RoleAccess.Create("Oba", requiresTwoFactor: false, isScoped: true, [Permissions.RecommendOffers, Permissions.DecideOffers]));

        var result = await RecommendAsync(new Actor("r-1", [BuiltInRoles.User, "Oba"], HasTwoFactor: false));

        Assert.Equal(AppErrors.OutsideScope, result.Error);
        Assert.Equal(OfferRecommendation.None, offer.Recommendation);
    }

    [Fact]
    public async Task ReturnSendsTheReasonToTheAuthorInTheSameSave()
    {
        Scope(CoordinatorScope.ForMainEvent("d-1", EventId));

        var result = await DecideAsync(As("d-1", Decider), OfferDecision.Return);

        Assert.True(result.Succeeded);
        Assert.Equal(OfferStatus.ReturnedForCorrection, offer.Status);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.OfferReturned, "Uzupełnij opis.", $"{FakeOfferLinks.Url}/{OfferId}"), (request.Kind, request.Quote, request.Url));
        Assert.Equal($"{AuthorId}@test.local", Assert.Single(database.Emails.Queued).To);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task DecisionNeedsTheApprovalWindow()
    {
        Scope(CoordinatorScope.ForMainEvent("d-1", EventId));
        time.SetUtcNow(new DateTimeOffset(2030, 4, 2, 10, 0, 0, TimeSpan.Zero));

        var result = await DecideAsync(As("d-1", Decider), OfferDecision.Accept);

        Assert.Equal(AppErrors.ApprovalWindowClosed, result.Error);
        Assert.Equal(OfferStatus.Submitted, offer.Status);
    }

    [Fact]
    public async Task DecisionOutsideScopeLooksLikeMissingOffer()
    {
        Scope(CoordinatorScope.ForMainEvent("d-1", 99));

        Assert.Equal(AppErrors.NotFound, (await DecideAsync(As("d-1", Decider), OfferDecision.Accept)).Error);
    }

    [Fact]
    public async Task OldVersionAndOwnOfferAreRejected()
    {
        Scope(CoordinatorScope.ForMainEvent("d-1", EventId));
        Scope(CoordinatorScope.ForMainEvent(AuthorId, EventId));

        Assert.Equal(AppErrors.Concurrency, (await DecideAsync(As("d-1", Decider), OfferDecision.Accept, "old")).Error);
        Assert.Equal(DomainErrors.OwnOffer, (await DecideAsync(As(AuthorId, Decider), OfferDecision.Accept)).Error);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task AdministratorReviewsOwnOfferWithoutEmailToThemselves()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, true, false, []));
        var admin = new Actor(AuthorId, [BuiltInRoles.Admin], HasTwoFactor: true);

        Assert.True((await RecommendAsync(admin)).Succeeded);
        Assert.True((await DecideAsync(admin, OfferDecision.Accept)).Succeeded);

        Assert.Equal((OfferRecommendation.Recommended, OfferStatus.Accepted), (offer.Recommendation, offer.Status));
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task CoordinatorOfAllOffersCannotDecideOwnOffer()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.ChiefCoordinator, false, false, [Permissions.DecideOffers, Permissions.RecommendOffers]));
        var chief = As(AuthorId, BuiltInRoles.ChiefCoordinator);

        Assert.Equal(DomainErrors.OwnOffer, (await RecommendAsync(chief)).Error);
        Assert.Equal(DomainErrors.OwnOffer, (await DecideAsync(chief, OfferDecision.Accept)).Error);
    }

    private sealed class CapturingComposer : IEmailComposer
    {
        public List<EmailRequest> Requests { get; } = [];

        public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(new EmailMessage(request.Recipient.Email, null, request.Kind, "", ""));
        }
    }
}