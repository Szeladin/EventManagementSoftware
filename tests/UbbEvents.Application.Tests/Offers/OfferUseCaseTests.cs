using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class OfferUseCaseTests
{
    private const string AuthorId = "author-1";
    private const int EventId = 5;
    private const int TypeId = 3;
    private const int UnitId = 7;
    private const int FieldId = 8;
    private const int GroupId = 9;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly Edition edition;
    private readonly ActivityType type;

    public OfferUseCaseTests()
    {
        edition = Edition.Create("Festiwal Nauki", "Science Festival", null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, new(2030, 2, 1), new(2030, 4, 1));
        edition.Publish();
        database.Editions.Store(1, edition);

        type = (ActivityType)database.Dictionaries.Store(DictionaryKind.ActivityType, TypeId, "Warsztat").WithId(TypeId);
        database.Dictionaries.Store(DictionaryKind.Unit, UnitId, "Wydział").WithId(UnitId);
        database.Dictionaries.Store(DictionaryKind.ScienceField, FieldId, "Informatyka").WithId(FieldId);
        database.Dictionaries.Store(DictionaryKind.TargetGroup, GroupId, "Uczniowie").WithId(GroupId);
        identity.Add(AuthorId);
    }

    private static OfferContent Content(string title = "Drukowanie 3D") =>
        new(EventId, TypeId, UnitId, FieldId, GroupId, title, "Projekt i wydruk.", 90, 2, 20, null, null);

    private static OfferInput Input(int? id = null, OfferContent? content = null, string? version = null) =>
        new(id, version, content ?? Content(), [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], []);

    private Offer StoreOffer(int id, string authorId = AuthorId) =>
        database.Offers.Store(id, Offer.Create(authorId, Content(), type, Input().Leaders, [], Now));

    private Task<Result<int>> SaveAsync(OfferInput input, string userId = AuthorId) =>
        new SaveOffer(database, Access.As(userId), time).ExecuteAsync(input);

    private Task<Result<int>> SubmitAsync(OfferInput input) =>
        new SubmitOffer(database, identity, new FakeComposer(), new FakeOfferLinks(), Access.As(AuthorId), time).ExecuteAsync(input);

    private Task<Result> CancelAsync(int id) => new CancelOffer(database, Access.As(AuthorId), time).ExecuteAsync(id);

    [Fact]
    public async Task NewDraftBelongsToTheSignedInAuthor()
    {
        var result = await SaveAsync(Input());

        Assert.True(result.Succeeded);
        var offer = Assert.Single(database.Offers.Added);
        Assert.Equal((AuthorId, OfferStatus.Draft), (offer.AuthorId, offer.Status));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task NewOfferNeedsAnOpenWindow()
    {
        edition.Unpublish(0);

        var result = await SaveAsync(Input());

        Assert.Equal(AppErrors.OfferWindowClosed, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task DraftIsSavedAfterTheWindowClosesButNotSubmitted()
    {
        StoreOffer(10);
        time.SetUtcNow(new DateTimeOffset(2030, 4, 2, 10, 0, 0, TimeSpan.Zero));

        var saved = await SaveAsync(Input(10, Content("Nowy tytuł"), FakeOfferRepository.CurrentVersion));
        var submitted = await SubmitAsync(Input(10, version: FakeOfferRepository.CurrentVersion));

        Assert.True(saved.Succeeded);
        Assert.Equal(AppErrors.OfferWindowClosed, submitted.Error);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task AnotherAuthorsOfferIsNotFound()
    {
        StoreOffer(10, "other-author");

        var result = await SaveAsync(Input(10, version: FakeOfferRepository.CurrentVersion));

        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.Equal(AppErrors.NotFound, (await CancelAsync(10)).Error);
    }

    [Fact]
    public async Task OldVersionIsRejected()
    {
        StoreOffer(10);

        var result = await SaveAsync(Input(10, version: "old"));

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task InactiveUnitIsRejectedUnlessAlreadyChosen()
    {
        StoreOffer(10);
        (await database.Dictionaries.FindAsync(DictionaryKind.Unit, UnitId))!.SetActive(false);

        var created = await SaveAsync(Input());
        var kept = await SaveAsync(Input(10, Content("Nowy tytuł"), FakeOfferRepository.CurrentVersion));

        Assert.Equal(AppErrors.OptionUnavailable, created.Error);
        Assert.True(kept.Succeeded);
    }

    [Fact]
    public async Task SubmitQueuesTheEmailInTheSameSave()
    {
        var result = await SubmitAsync(Input());

        Assert.True(result.Succeeded);
        Assert.Equal(OfferStatus.Submitted, Assert.Single(database.Offers.Added).Status);
        var email = Assert.Single(database.Emails.Queued);
        Assert.Equal(($"{AuthorId}@test.local", EmailKinds.OfferSubmitted, FakeOfferLinks.Url), (email.To, email.Subject, email.HtmlBody));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task IncompleteOfferIsNotSubmitted()
    {
        var result = await SubmitAsync(Input(content: Content() with { Description = null }));

        Assert.Equal(DomainErrors.OfferIncomplete, result.Error);
        Assert.Empty(database.Emails.Queued);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task SubmittedOfferStaysInItsEdition()
    {
        var offer = StoreOffer(10);
        offer.Submit(type, AuthorId, Now);
        var other = Edition.Create("Inna edycja", null, null, null, new(2030, 6, 1), new(2030, 6, 2)).WithId(2);
        other.AddMainEvent("Wykłady", null, null, null, new(2030, 6, 1), new(2030, 6, 2)).WithId(6);
        other.SetTimeWindow(TimeWindowKind.OfferSubmission, new(2030, 2, 1), new(2030, 4, 1));
        other.Publish();
        database.Editions.Store(2, other);

        var result = await SaveAsync(Input(10, Content() with { MainEventId = 6 }, FakeOfferRepository.CurrentVersion));

        Assert.Equal(AppErrors.OfferWindowClosed, result.Error);
    }

    [Fact]
    public async Task CancelRemovesDraftAndCancelsSubmittedOffer()
    {
        var draft = StoreOffer(10);
        var submitted = StoreOffer(11);
        submitted.Submit(type, AuthorId, Now);

        Assert.True((await CancelAsync(10)).Succeeded);
        Assert.True((await CancelAsync(11)).Succeeded);

        Assert.Equal(draft, Assert.Single(database.Offers.Removed));
        Assert.Equal(OfferStatus.Cancelled, submitted.Status);
    }

    [Fact]
    public async Task OwnOfferIsReadWithActions()
    {
        var queries = new FakeOfferQueries();

        var offer = await new GetMyOffer(queries, Access.As(AuthorId), time).ExecuteAsync(10);

        Assert.Equal(AuthorId, queries.AuthorId);
        Assert.Equal((true, false, true), (offer!.CanEdit, offer.CanSubmit, offer.CanCancel));
        Assert.False(offer.CanRevise);
    }

    [Fact]
    public async Task SignedOutVisitorCannotSave() =>
        await Assert.ThrowsAsync<AccessDeniedException>(() => new SaveOffer(database, Access.Guard(null), time).ExecuteAsync(Input()));
}
public sealed class FakeReservationLinks : IReservationLinks
{
    public string MyReservations() => "https://test/reservations";
}

public sealed class FakeOfferLinks : IOfferLinks
{
    public const string Url = "https://test/offers";

    public string MyOffers() => Url;

    public string Offer(int id) => $"{Url}/{id}";
}

public sealed class FakeOfferQueries : IOfferQueries
{
    public string? AuthorId { get; private set; }

    public Task<IReadOnlyList<MyOfferListItem>> ListMineAsync(string authorId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MyOfferListItem>>([]);

    public Task<bool> SubmissionOpenAsync(DateOnly today, CancellationToken ct = default) => Task.FromResult(false);

    public Task<OfferDetails?> GetMineAsync(int id, string authorId, DateOnly today, CancellationToken ct = default)
    {
        AuthorId = authorId;
        var content = new OfferContent(5, null, null, null, null, "Szkic", null, null, null, null, null, null);
        return Task.FromResult<OfferDetails?>(new OfferDetails(
            id, OfferStatus.Draft, "v1", content, [], [], 1, "Festiwal", null, "Piknik", null,
            IsEditable: true, CanSubmit: true, CanWithdraw: true, SubmissionOpen: false,
            null, DateTimeOffset.MinValue, null, [], AcceptsChangeRequests: false, EventEnded: false, null, null, [], []));
    }

    public Task<OfferFormOptions> FormOptionsAsync(int? offerId, string authorId, DateOnly today, CancellationToken ct = default) =>
        Task.FromResult(new OfferFormOptions([], [], [], [], [], [], []));
}