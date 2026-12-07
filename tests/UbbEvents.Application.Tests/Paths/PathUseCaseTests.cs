using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Paths;

public sealed class PathUseCaseTests
{
    private const string Planner = "Planowanie";
    private const int EventId = 4;
    private const int OtherEventId = 9;
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly PathDetails Details = new(
        "Ścieżka chemiczna", null, null, null, Day, "Hol główny", new TimeOnly(9, 45), PathMode.Exclusive, null, ReservationKinds.Group);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeWaitlistSignal signal = new();
    private readonly MainEvent mainEvent;

    public PathUseCaseTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Planner, requiresTwoFactor: false, isScoped: true, [Permissions.PlanSchedule]));
        database.Scopes.Store(1, CoordinatorScope.ForMainEvent("p-1", EventId));
        database.Scopes.Store(2, CoordinatorScope.ForMainEvent("p-2", OtherEventId));

        var edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        edition.AddMainEvent("Noc", null, null, null, Day, Day).WithId(OtherEventId);
        database.Editions.Store(1, edition);

        database.Paths.Terms.AddRange(
            Term(51, 10, 0, 11, 0),
            Term(52, 11, 30, 12, 30),
            Term(53, 10, 30, 11, 15),
            Term(54, 10, 0, 11, 0) with { Date = Day.AddDays(1) });
    }

    private static PathTerm Term(int slotId, int startHour, int startMinute, int endHour, int endMinute, bool cancelled = false) =>
        new(slotId, EventId, Day, new TimeOnly(startHour, startMinute), new TimeOnly(endHour, endMinute), 20, 0, cancelled);

    private static Actor As(string userId, params string[] extra) => new(userId, [BuiltInRoles.User, .. extra], HasTwoFactor: false);

    private AccessGuard Guard(string user = "p-1") => new(new FakeActor(As(user, Planner)), roles);

    private ReservationEmails Emails => new(identity, new FakeComposer(), new FakeReservationLinks());

    private Task<Result<int>> SaveAsync(int[] slots, int? pathId = null, string user = "p-1", string? version = null, PathDetails? details = null) =>
        new SavePath(database, roles, Guard(user)).ExecuteAsync(new SavePathInput(pathId, EventId, details ?? Details, slots, version));

    private EducationPath Stored(int id, params int[] slots)
    {
        var path = EducationPath.Create(mainEvent, Details, [.. database.Paths.Terms.Where(t => slots.Contains(t.SlotId))]).WithId(id);
        database.Paths.Add(path);
        return path;
    }

    [Fact]
    public async Task PathsNeedPlanningPermission()
    {
        var guard = new AccessGuard(new FakeActor(As("u-1")), roles);

        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new SavePath(database, roles, guard).ExecuteAsync(new SavePathInput(null, EventId, Details, [51], null)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => new RemovePath(database, roles, guard).ExecuteAsync(1));
    }

    [Fact]
    public async Task PlannerCreatesPathFromTermsOfTheDay()
    {
        var result = await SaveAsync([52, 51]);

        Assert.True(result.Succeeded);
        var path = Assert.Single(database.Paths.Stored);
        Assert.Equal([51, 52], path.Slots.Select(s => s.SlotId).Order());
        Assert.Equal((EventId, "Ścieżka chemiczna", false), (path.MainEventId, path.NamePl, path.IsPublished));
    }

    [Fact]
    public async Task PathOutsideScopeLooksMissing()
    {
        Stored(3, 51);

        Assert.Equal(AppErrors.NotFound, (await SaveAsync([51], user: "p-2")).Error);
        Assert.Equal(AppErrors.NotFound, (await SaveAsync([51], pathId: 3, user: "p-2")).Error);
        Assert.Equal(AppErrors.NotFound, (await new RemovePath(database, roles, Guard("p-2")).ExecuteAsync(3)).Error);
        Assert.Single(database.Paths.Stored);
    }

    [Fact]
    public async Task TermsMustExistShareTheDayAndNotOverlap()
    {
        Assert.Equal(DomainErrors.PathSlotsMismatch, (await SaveAsync([51, 99])).Error);
        Assert.Equal(DomainErrors.PathSlotsMismatch, (await SaveAsync([51, 54])).Error);
        Assert.Equal(DomainErrors.PathSlotsOverlap, (await SaveAsync([51, 53])).Error);
        Assert.Empty(database.Paths.Stored);
    }

    [Fact]
    public async Task StaleVersionDoesNotOverwriteAnotherChange()
    {
        var path = Stored(3, 51);
        var seen = PathVersion.Of(path);

        Assert.Equal(AppErrors.Concurrency, (await SaveAsync([51, 52], pathId: 3)).Error);
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync([51, 52], pathId: 3, version: seen + " ")).Error);
        Assert.Single(path.Slots);
        Assert.Empty(database.Paths.Touched);
        Assert.True((await SaveAsync([51, 52], pathId: 3, version: seen)).Succeeded);
        Assert.Equal(2, path.Slots.Count);
        Assert.Same(path, Assert.Single(database.Paths.Touched));
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync([51], pathId: 3, version: seen)).Error);
    }

    [Fact]
    public void VersionFollowsEverythingThePlannerEdits()
    {
        var path = Stored(3, 51);
        var versions = new List<string> { PathVersion.Of(path) };
        void Change(PathDetails details, params int[] slots)
        {
            path.Update(mainEvent, details, [.. database.Paths.Terms.Where(t => slots.Contains(t.SlotId))]);
            versions.Add(PathVersion.Of(path));
        }

        Change(Details with { NamePl = "Inna" }, 51);
        Change(Details with { NameEn = "Other" }, 51);
        Change(Details with { DescriptionPl = "Opis" }, 51);
        Change(Details with { DescriptionEn = "Text" }, 51);
        Change(Details with { MeetingPoint = "Dziedziniec" }, 51);
        Change(Details with { MeetingTime = new TimeOnly(7, 15) }, 51);
        Change(Details with { Mode = PathMode.Limited, Capacity = 7 }, 51);
        Change(Details with { Mode = PathMode.Limited, Capacity = 8 }, 51);
        Change(Details with { AllowedKinds = ReservationKinds.All }, 51);
        Change(Details, 51, 52);
        path.Publish();
        versions.Add(PathVersion.Of(path));
        path.Cancel("Odwołana.");
        versions.Add(PathVersion.Of(path));

        Assert.Equal(versions.Count, versions.Distinct().Count());
    }

    [Fact]
    public async Task OnlyPathWithTermsIsPublished()
    {
        var empty = Stored(3);
        var full = Stored(4, 51);
        var publish = new SetPathPublished(database, roles, Guard());

        Assert.Equal(DomainErrors.PathEmpty, (await publish.ExecuteAsync(3, published: true)).Error);
        Assert.True((await publish.ExecuteAsync(4, published: true)).Succeeded);
        Assert.True(full.IsPublished);
        Assert.True((await publish.ExecuteAsync(4, published: false)).Succeeded);
        Assert.False(full.IsPublished || empty.IsPublished);
    }

    [Fact]
    public async Task CancelledPathComesBackOnlyWithActiveTerms()
    {
        var path = Stored(3, 51, 52);

        Assert.True((await new CancelPath(database, roles, Emails, signal, Guard(), time).ExecuteAsync(3, "Za mało chętnych.")).Succeeded);
        Assert.Equal((PathStatus.Cancelled, "Za mało chętnych."), (path.Status, path.CancellationMessage));
        Assert.Equal(DomainErrors.PathCancelled, (await SaveAsync([51], pathId: 3, version: PathVersion.Of(path))).Error);

        var term = database.Paths.Terms[1];
        database.Paths.Terms[1] = term with { IsCancelled = true };
        var restore = new RestorePath(database, roles, Guard(), time);
        Assert.Equal(DomainErrors.PathRestoreTerms, (await restore.ExecuteAsync(3)).Error);

        database.Paths.Terms[1] = term with { Date = term.Date.AddDays(1) };
        Assert.Equal(DomainErrors.PathSlotsMismatch, (await restore.ExecuteAsync(3)).Error);

        database.Paths.Terms.RemoveAt(1);
        Assert.Equal(DomainErrors.PathRestoreTerms, (await restore.ExecuteAsync(3)).Error);
        Assert.False(path.IsActive);

        database.Paths.Terms.Insert(1, term);
        Assert.True((await restore.ExecuteAsync(3)).Succeeded);
        Assert.True(path.IsActive);
    }

    [Fact]
    public async Task PathThatHadReservationsCannotBeRemoved()
    {
        Stored(3, 51);
        Stored(4, 52);
        database.Paths.WithReservations.Add(3);
        var remove = new RemovePath(database, roles, Guard());

        Assert.Equal(DomainErrors.PathHasReservations, (await remove.ExecuteAsync(3)).Error);
        Assert.True((await remove.ExecuteAsync(4)).Succeeded);
        Assert.Equal([3], database.Paths.Stored.Select(p => p.Id));
    }

    [Fact]
    public async Task PointsAreSavedRemovedAndCopiedOnce()
    {
        var path = Stored(3, 51);
        var other = Stored(4, 52);
        var lunch = new PathPointInput(new TimeOnly(12, 30), new TimeOnly(13, 0), "Obiad", "Lunch", "Stołówka");
        var save = new SavePathPoint(database, roles, Guard());

        Assert.True((await save.ExecuteAsync(new SavePathPointInput(4, null, lunch))).Succeeded);
        Assert.Equal(DomainErrors.PathPointTimes,
            (await save.ExecuteAsync(new SavePathPointInput(4, null, lunch with { EndTime = new TimeOnly(12, 0) }))).Error);

        var copy = new CopyPathPoints(database, roles, Guard());
        Assert.Equal(1, (await copy.ExecuteAsync(3, 4)).Value);
        Assert.Equal(0, (await copy.ExecuteAsync(3, 4)).Value);
        Assert.Equal("Obiad", Assert.Single(path.Points).NamePl);

        var point = Assert.Single(other.Points);
        Assert.True((await new RemovePathPoint(database, roles, Guard()).ExecuteAsync(4, point.Id)).Succeeded);
        Assert.Empty(other.Points);
    }

    [Fact]
    public async Task BannerTakesOnlyOwnPathImage()
    {
        var path = Stored(3, 51);
        var own = StoredImage.Create(Guid.NewGuid(), ImageOwner.Path, "p-1", true, 1920, 1080, 3, ImageSizes.Large, time.GetUtcNow());
        var cover = StoredImage.Create(Guid.NewGuid(), ImageOwner.Edition, "p-1", true, 1920, 1080, 3, ImageSizes.Large, time.GetUtcNow());
        database.Images.Stored.AddRange(own, cover);
        var set = new SetPathImage(database, roles, Guard());

        Assert.False((await set.ExecuteAsync(3, cover.Id)).Succeeded);
        Assert.Null(path.ImageId);
        Assert.True((await set.ExecuteAsync(3, own.Id)).Succeeded);
        Assert.Equal(own.Id, path.ImageId);
        Assert.Equal(AppErrors.NotFound, (await new SetPathImage(database, roles, Guard("p-2")).ExecuteAsync(3, null)).Error);
    }

    [Fact]
    public async Task PointsAreNotCopiedFromPathOutsideScope()
    {
        Stored(3, 51);
        var foreignTerm = new PathTerm(61, OtherEventId, Day, new TimeOnly(9, 0), new TimeOnly(10, 0), 20, 0, false);
        var foreignEvent = (await database.Editions.FindByMainEventAsync(OtherEventId))!.MainEvents.First(m => m.Id == OtherEventId);
        var foreign = EducationPath.Create(foreignEvent, Details, [foreignTerm]).WithId(5);
        foreign.AddPoint(new PathPointInput(new TimeOnly(12, 30), new TimeOnly(13, 0), "Obiad", null, null));
        database.Paths.Add(foreign);

        Assert.Equal(AppErrors.NotFound, (await new CopyPathPoints(database, roles, Guard()).ExecuteAsync(3, 5)).Error);
        Assert.Empty(database.Paths.Stored[0].Points);
    }
}