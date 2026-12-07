using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Offers;

public sealed class ChangeDecisionTests
{
    private const string AuthorId = "author-1";
    private const string Decider = "Decydujący";
    private const int OfferId = 10;
    private const int EventId = 5;

    private static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ImageId = Guid.NewGuid();

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly CapturingComposer composer = new();
    private readonly FakeTimeProvider time = new(Now);
    private readonly Offer offer;
    private readonly StoredImage image;

    public ChangeDecisionTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Decider, requiresTwoFactor: false, isScoped: true, [Permissions.DecideOffers]));
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(1);
        edition.AddMainEvent("Piknik", null, null, null, new(2030, 5, 20), new(2030, 5, 22)).WithId(EventId);
        database.Editions.Store(1, edition);
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("d-1", EventId));
        identity.Add(AuthorId);

        image = StoredImage.Create(ImageId, ImageOwner.Offer, AuthorId, true, 1600, 900, 3, ImageSizes.Small, Now);
        database.Images.Stored.Add(image);
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 20, null, null, ImageId);
        offer = Offer.Create(AuthorId, content, type, Leaders, [], Now);
        offer.Submit(type, AuthorId, Now);
        offer.Decide(OfferDecision.Accept, null, "d-1", Now);
        database.Offers.Store(OfferId, offer);
    }

    private static IReadOnlyList<OfferLeaderData> Leaders => [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")];

    private OfferChangeRequest Propose(Guid? imageId = null) =>
        database.Offers.Pending[OfferId] = OfferChangeRequest.Create(
            OfferId, AuthorId, new OfferChange("Druk 3D od podstaw", 90, 1, 20, null, null, Leaders, [], imageId ?? ImageId), Now);

    private Task<OfferChangeDecision> DecideAsync(bool accept, string user = "d-1") =>
        new DecideOfferChange(
            database, roles, identity, composer, new FakeOfferLinks(),
            new OfferTermsUpdater(new ReservationTermEmails(new ReservationEmails(identity, composer, new FakeReservationLinks())), time), Guard(user), time)
            .ExecuteAsync(new ChangeDecisionInput(OfferId, FakeOfferRepository.CurrentVersion, accept, "Uzasadnienie."));

    private Task<Result> RemoveImageAsync(string? reason, string user = "d-1") =>
        new RemoveOfferImage(database, roles, identity, composer, new FakeOfferLinks(), Guard(user), time)
            .ExecuteAsync(new ImageRemovalInput(OfferId, reason));

    private AccessGuard Guard(string userId) => new(new FakeActor(new(userId, [BuiltInRoles.User, Decider], false)), roles);

    [Fact]
    public async Task AcceptedChangeReplacesTheOfferValues()
    {
        var pending = Propose();

        var result = await DecideAsync(accept: true);

        Assert.True(result.Succeeded);
        Assert.Equal(("Druk 3D od podstaw", OfferChangeStatus.Accepted), (offer.Title, pending.Status));
        Assert.Equal(EmailKinds.OfferChangeAccepted, Assert.Single(composer.Requests).Kind);
    }

    [Fact]
    public async Task RejectedChangeKeepsTheOfferAndExplainsWhy()
    {
        var pending = Propose();

        var result = await DecideAsync(accept: false);

        Assert.True(result.Succeeded);
        Assert.Equal(("Druk 3D", OfferChangeStatus.Rejected), (offer.Title, pending.Status));
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.OfferChangeRejected, "Uzasadnienie."), (request.Kind, request.Quote));
    }

    [Fact]
    public async Task OwnChangeIsDecidedOnlyByAdministratorAndWithoutEmail()
    {
        Propose();
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent(AuthorId, EventId));
        Assert.Equal(DomainErrors.OwnOffer, (await DecideAsync(accept: true, AuthorId)).Error);

        roles.Roles.RemoveAll(r => r.Name == Decider);
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, true, false, []));
        var guard = new AccessGuard(new FakeActor(new(AuthorId, [BuiltInRoles.Admin], HasTwoFactor: true)), roles);
        var result = await new DecideOfferChange(
                database, roles, identity, composer, new FakeOfferLinks(),
                new OfferTermsUpdater(new ReservationTermEmails(new ReservationEmails(identity, composer, new FakeReservationLinks())), time), guard, time)
            .ExecuteAsync(new ChangeDecisionInput(OfferId, FakeOfferRepository.CurrentVersion, true, null));

        Assert.True(result.Succeeded);
        Assert.Equal("Druk 3D od podstaw", offer.Title);
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task OptionDeletedInTheMeantimeIsExplained()
    {
        Propose();
        database.NextSave = Result.Fail(AppErrors.InUse);

        Assert.Equal(AppErrors.ProposedOptionDeleted, (await DecideAsync(accept: true)).Error);
    }

    [Fact]
    public async Task NoPendingChangeAndEndedEventAreRejected()
    {
        Assert.Equal(DomainErrors.ChangeNotPending, (await DecideAsync(accept: true)).Error);

        Propose();
        time.SetUtcNow(new DateTimeOffset(2030, 5, 23, 10, 0, 0, TimeSpan.Zero));
        Assert.Equal(AppErrors.OfferEventEnded, (await DecideAsync(accept: true)).Error);
        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task RemovedImageDisappearsFromOfferAndProposal()
    {
        var pending = Propose();

        var result = await RemoveImageAsync("Na zdjęciu widać dane osobowe.");

        Assert.True(result.Succeeded);
        Assert.Null(offer.ImageId);
        Assert.Null(pending.Proposed.ImageId);
        Assert.Equal((ImageStatus.Removed, "d-1"), (image.Status, image.RemovedById));
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.OfferImageRemoved, "Na zdjęciu widać dane osobowe."), (request.Kind, request.Quote));
    }

    [Fact]
    public async Task OwnImageIsRemovedWithoutEmailToTheRemover()
    {
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent(AuthorId, EventId));

        var result = await RemoveImageAsync("Zdjęcie do wymiany.", AuthorId);

        Assert.True(result.Succeeded);
        Assert.Null(offer.ImageId);
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task RemovalNeedsReasonAndScope()
    {
        Assert.Equal(DomainErrors.NameRequired, (await RemoveImageAsync(" ")).Error);
        Assert.Equal(AppErrors.NotFound, (await RemoveImageAsync("Powód", user: "d-2")).Error);
        Assert.Equal((ImageId, ImageStatus.Uploaded), (offer.ImageId!.Value, image.Status));
        Assert.Equal(0, database.Saves);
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