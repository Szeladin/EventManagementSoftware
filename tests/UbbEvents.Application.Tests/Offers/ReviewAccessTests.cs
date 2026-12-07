using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class ReviewAccessTests
{
    private const string Recommender = "Opiniujący";
    private const string Decider = "Decydujący";
    private const int OfferId = 10;
    private const int EventId = 5;
    private const int EditionId = 1;
    private const int UnitId = 7;

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeReviewQueries queries = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 3, 1, 10, 0, 0, TimeSpan.Zero));

    public ReviewAccessTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Recommender, requiresTwoFactor: false, isScoped: true, [Permissions.RecommendOffers]));
        roles.Roles.Add(RoleAccess.Create(Decider, requiresTwoFactor: false, isScoped: true, [Permissions.DecideOffers]));
        roles.Roles.Add(RoleAccess.Create(Access.RoomKeeper, requiresTwoFactor: false, isScoped: false, [Permissions.ManageLocations]));
    }

    private static Actor As(string userId, string role) => new(userId, [BuiltInRoles.User, role], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private Task<OfferForReview?> GetAsync(Actor actor) =>
        new GetOfferForReview(queries, database, roles, Guard(actor), time).ExecuteAsync(OfferId);

    [Fact]
    public async Task OptionsTellWhatTheRoleAllows()
    {
        var options = (Actor actor) => new GetOfferReviewOptions(queries, database, roles, Guard(actor)).ExecuteAsync();
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        database.Scopes.Store(2, CoordinatorScope.ForUnit("r-1", EditionId, UnitId));

        var decider = await options(As("d-1", Decider));
        var recommender = await options(As("r-1", Recommender));

        Assert.Equal((false, true), (decider.CanRecommend, decider.CanDecide));
        Assert.Equal((true, false), (recommender.CanRecommend, recommender.CanDecide));
        await Assert.ThrowsAsync<AccessDeniedException>(() => options(As("k-1", Access.RoomKeeper)));
    }

    [Fact]
    public async Task ListNeedsRecommendationOrDecision()
    {
        var list = (Actor actor) => new ListOffersForReview(queries, database, roles, Guard(actor), time)
            .ExecuteAsync(new OfferReviewFilter(), 0, 500);

        await Assert.ThrowsAsync<AccessDeniedException>(() => list(As("keeper", Access.RoomKeeper)));
        await list(As("r-1", Recommender));
        await list(As("d-1", Decider));

        Assert.Equal((ListOffersForReview.MaxPageSize, "d-1"), (queries.Take, queries.UserId));
    }

    [Fact]
    public async Task ExportUsesTheListFilterAndIsRecordedInTheJournal()
    {
        var export = (Actor actor) => new ExportOffers(queries, database, roles, Guard(actor), time)
            .ExecuteAsync(new OfferReviewFilter(Search: "druk", Worklist: OfferWorklist.ToDecide));

        await Assert.ThrowsAsync<AccessDeniedException>(() => export(As("keeper", Access.RoomKeeper)));
        var result = await export(As("d-1", Decider));

        Assert.Equal(("druk", OfferWorklist.ToDecide, "d-1"), (queries.ExportedFilter!.Search, queries.ExportedFilter.Worklist, queries.UserId));
        Assert.Equal((1, 1), (result.Offers.Count, result.Leaders.Count));
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.Export, "d-1", "Offer"), (entry.Action, entry.UserId, entry.EntityType));
        Assert.Contains(entry.Changes!, c => c.Field == "Rows" && c.After == "1");
    }

    [Fact]
    public async Task EquipmentExportUsesOnlyEditionUnitAndTypeFilters()
    {
        var export = (Actor actor) => new ExportEquipment(queries, database, roles, Guard(actor), time)
            .ExecuteAsync(new OfferReviewFilter(Search: "druk", EditionId: 1, UnitId: 7, ActivityTypeId: 3, Status: OfferStatus.Submitted, MainEventId: 5));

        await Assert.ThrowsAsync<AccessDeniedException>(() => export(As("keeper", Access.RoomKeeper)));
        var result = await export(As("r-1", Recommender));

        Assert.Equal(new OfferReviewFilter(EditionId: 1, UnitId: 7, ActivityTypeId: 3, MainEventId: 5), queries.ExportedFilter);
        Assert.Equal((1, 1), (result.Totals.Count, result.Items.Count));
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.Export, "r-1", "OfferEquipment"), (entry.Action, entry.UserId, entry.EntityType));
    }

    [Fact]
    public async Task OfferOutsideScopeLooksLikeMissing()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", 99));

        Assert.Null(await GetAsync(As("d-1", Decider)));
        Assert.Empty(database.AuditLog.Entries);
    }

    [Fact]
    public async Task DeciderInScopeDecidesAndReadIsRecorded()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));

        var offer = (await GetAsync(As("d-1", Decider)))!;

        Assert.Equal((true, false, false), (offer.CanDecide, offer.CanRecommend, offer.IsOwn));
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal((AuditAction.ReadPersonalData, "10"), (entry.Action, entry.EntityId));
    }

    [Fact]
    public async Task ReloadAfterAnActionIsNotRecordedAsAnotherRead()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        var useCase = new GetOfferForReview(queries, database, roles, Guard(As("d-1", Decider)), time);

        await useCase.ExecuteAsync(OfferId);
        var reloaded = await useCase.ExecuteAsync(OfferId, recordRead: false);

        Assert.NotNull(reloaded);
        Assert.Single(database.AuditLog.Entries);
    }

    [Fact]
    public async Task WithoutTheJournalEntryThereIsNoData()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        database.NextSave = Result.Fail(AppErrors.Concurrency);
        var decider = As("d-1", Decider);

        await Assert.ThrowsAsync<InvalidOperationException>(() => GetAsync(decider));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ExportOffers(queries, database, roles, Guard(decider), time).ExecuteAsync(new OfferReviewFilter()));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ExportEquipment(queries, database, roles, Guard(decider), time).ExecuteAsync(new OfferReviewFilter()));
    }

    [Fact]
    public async Task RecommenderInUnitScopeOnlyRecommends()
    {
        database.Scopes.Store(1, CoordinatorScope.ForUnit("r-1", EditionId, UnitId));

        var offer = (await GetAsync(As("r-1", Recommender)))!;

        Assert.Equal((true, false), (offer.CanRecommend, offer.CanDecide));
    }

    [Fact]
    public async Task OwnOfferIsVisibleButNotDecided()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent(FakeReviewQueries.AuthorId, EventId));

        var offer = (await GetAsync(As(FakeReviewQueries.AuthorId, Decider)))!;

        Assert.Equal((true, false, false), (offer.IsOwn, offer.ReviewsOwn, offer.CanDecide));
    }

    [Fact]
    public async Task AdministratorDecidesAlsoOwnOffer()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, true, false, []));

        var own = (await GetAsync(new Actor(FakeReviewQueries.AuthorId, [BuiltInRoles.Admin], HasTwoFactor: true)))!;
        var other = (await GetAsync(new Actor("admin-2", [BuiltInRoles.Admin], HasTwoFactor: true)))!;

        Assert.Equal((true, true, true, true), (own.IsOwn, own.ReviewsOwn, own.CanDecide, own.CanRecommend));
        Assert.Equal((false, false, true), (other.IsOwn, other.ReviewsOwn, other.CanDecide));
    }

    [Fact]
    public async Task DraftIsNotShown()
    {
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        queries.Status = OfferStatus.Draft;

        Assert.Null(await GetAsync(As("d-1", Decider)));
    }
}

public sealed class FakeReviewQueries : IOfferReviewQueries
{
    public const string AuthorId = "author-1";

    public const int ExportedOfferId = 10;

    public OfferStatus Status { get; set; } = OfferStatus.Submitted;

    public string? UserId { get; private set; }

    public int Take { get; private set; }

    public Task<OfferReviewPage> ListAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, int skip, int take, DateOnly today, CancellationToken ct = default)
    {
        (UserId, Take) = (userId, take);
        return Task.FromResult(new OfferReviewPage([], 0));
    }

    public OfferReviewFilter? ExportedFilter { get; private set; }

    public Task<EquipmentExport> EquipmentAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default)
    {
        (UserId, ExportedFilter) = (userId, filter);
        return Task.FromResult(new EquipmentExport(
            [new EquipmentTotalRow("Piknik", null, "Rzutnik", null, 2, 1)],
            [new EquipmentOfferRow(ExportedOfferId, "Druk 3D", OfferStatus.Accepted, "Piknik", null, null, null, "Rzutnik", null, 2, "Kartki")]));
    }

    public Task<OfferExport> ExportAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default)
    {
        (UserId, ExportedFilter) = (userId, filter);
        OfferExportRow row = new(
            ExportedOfferId, "Druk 3D", Status, OfferRecommendation.None, "Festiwal", null, "Piknik", null, null, null, null, null, null, null,
            null, null, 90, 2, 20, "Anna Nowak", "anna@example.com", null, DateTimeOffset.MinValue);
        return Task.FromResult(new OfferExport([row], [new OfferLeaderExportRow(ExportedOfferId, "Druk 3D", "Jan", "Kowal", "jan@example.com")]));
    }

    public UsageTarget? Target { get; private set; }

    public OfferReviewAccess? UsageAccess { get; private set; }

    public Task<OfferUsage> UsageAsync(OfferReviewAccess access, string userId, UsageTarget target, CancellationToken ct = default)
    {
        (UsageAccess, UserId, Target) = (access, userId, target);
        return Task.FromResult(new OfferUsage([], 0, 0, 0, 0));
    }

    public Task<OfferReviewOptions> OptionsAsync(CancellationToken ct = default) => Task.FromResult(new OfferReviewOptions([], [], [], []));

    public Task<OfferReviewDetails?> GetAsync(int id, DateOnly today, CancellationToken ct = default)
    {
        var content = new OfferContent(5, 3, 7, 8, 9, "Druk 3D", "Opis", 90, 2, 20, null, null);
        var offer = new OfferDetails(
            id, Status, "v1", content, [], [], 1, "Festiwal", null, "Piknik", null,
            IsEditable: true, CanSubmit: false, CanWithdraw: true, SubmissionOpen: true,
            null, DateTimeOffset.MinValue, null, [], AcceptsChangeRequests: false, EventEnded: false, null, null, [], []);
        return Task.FromResult<OfferReviewDetails?>(new OfferReviewDetails(
            offer, AuthorId, "Anna Nowak", "anna@example.com", OfferRecommendation.None, null, null, null, false, null, null,
            TimeWindowState.Open, null, null, new Dictionary<string, string>(), new OfferFormOptions([], [], [], [], [], [], [])));
    }
}