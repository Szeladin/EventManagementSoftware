using Microsoft.Extensions.Time.Testing;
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

public sealed class CommentTests
{
    private const string AuthorId = "author-1";
    private const string Decider = "Decydujący";
    private const int OfferId = 10;
    private const int EventId = 5;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly CapturingComposer composer = new();
    private readonly FakeCommentSignals signals = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly ActivityType type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);

    public CommentTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Decider, requiresTwoFactor: false, isScoped: true, [Permissions.DecideOffers]));
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        database.Editions.Store(1, edition);
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        identity.Add(AuthorId);
    }

    private Offer StoreOffer(bool submitted = true)
    {
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 20, null, null);
        var offer = Offer.Create(AuthorId, content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Now);
        if (submitted)
        {
            offer.Submit(type, AuthorId, Now);
        }

        return database.Offers.Store(OfferId, offer);
    }

    private Task<Result> AuthorAsync(string? content) =>
        new CommentMyOffer(database, signals, Access.As(AuthorId), time).ExecuteAsync(OfferId, content);

    private Task<Result> CoordinatorAsync(string userId, string? content) =>
        new CommentOfferForReview(
                database, roles, identity, composer, new FakeOfferLinks(), signals,
                new AccessGuard(new FakeActor(new(userId, [BuiltInRoles.User, Decider], false)), roles), time)
            .ExecuteAsync(OfferId, content);

    [Fact]
    public async Task AuthorReplyIsSavedWithoutEmail()
    {
        var offer = StoreOffer();

        var result = await AuthorAsync(" Dziękuję, poprawię. ");

        Assert.True(result.Succeeded);
        Assert.Equal("Dziękuję, poprawię.", Assert.Single(offer.Comments).Content);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task DraftTakesNoComments()
    {
        StoreOffer(submitted: false);

        Assert.Equal(DomainErrors.CommentsUnavailable, (await AuthorAsync("Pytanie")).Error);
    }

    [Fact]
    public async Task CoordinatorCommentGoesToTheAuthorWithItsText()
    {
        StoreOffer();

        var result = await CoordinatorAsync("d-1", "Proszę o krótszy opis.");

        Assert.True(result.Succeeded);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.OfferCommented, "Proszę o krótszy opis."), (request.Kind, request.Quote));
        Assert.Single(database.Emails.Queued);
    }

    [Fact]
    public async Task EmptyCommentAndOfferOutsideScopeAreRejected()
    {
        StoreOffer();

        Assert.Equal(DomainErrors.CommentRequired, (await CoordinatorAsync("d-1", "  ")).Error);
        Assert.Equal(AppErrors.NotFound, (await CoordinatorAsync("d-2", "Uwaga")).Error);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task EverySavedCommentSignalsTheOfferAndRejectedOnesDoNot()
    {
        StoreOffer();

        await AuthorAsync("  ");
        await CoordinatorAsync("d-1", "");
        await CoordinatorAsync("d-2", "Uwaga");
        Assert.Empty(signals.Notified);

        await AuthorAsync("Pytanie");
        await CoordinatorAsync("d-1", "Odpowiedź");
        Assert.Equal([OfferId, OfferId], signals.Notified);

        database.NextSave = Result.Fail(AppErrors.Concurrency);
        await AuthorAsync("Niezapisany");
        database.NextSave = Result.Fail(AppErrors.Concurrency);
        await CoordinatorAsync("d-1", "Niezapisany");
        Assert.Equal(2, signals.Notified.Count);
    }

    private sealed class FakeCommentSignals : ICommentSignals
    {
        public List<int> Notified { get; } = [];

        public void Notify(int offerId) => Notified.Add(offerId);

        public IDisposable Subscribe(int offerId, Action added) => throw new NotSupportedException();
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