using UbbEvents.Application.Accounts;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Tests.Offers;

public sealed class UsageUseCaseTests
{
    private const string Librarian = "Opiekun słowników";

    private readonly FakeDatabase database = new();
    private readonly FakeAccess roles = new();
    private readonly FakeReviewQueries queries = new();

    public UsageUseCaseTests()
    {
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, false, false, []));
        roles.Roles.Add(RoleAccess.Create(Librarian, false, false, [Permissions.ManageDictionaries]));
        roles.Roles.Add(RoleAccess.Create(Access.RoomKeeper, false, false, [Permissions.ManageLocations]));
        roles.Roles.Add(RoleAccess.Create("Decydujący", false, false, [Permissions.DecideOffers, Permissions.ManageLocations]));
        database.Dictionaries.Store(DictionaryKind.Unit, 7, "Wydział A");
        database.Locations.Store(buildingId: 3, id: 20, "A101");
        database.Locations.StoreTemporary(1, 10, "Namiot");
    }

    private static Actor As(string role) => new("user-1", [BuiltInRoles.User, role], HasTwoFactor: false);

    private AccessGuard Guard(Actor actor) => new(new FakeActor(actor), roles);

    private Task<OfferUsage?> EntryAsync(Actor actor, int id = 7, DictionaryKind kind = DictionaryKind.Unit) =>
        new GetDictionaryUsage(queries, database, roles, Guard(actor)).ExecuteAsync(kind, id);

    private Task<OfferUsage?> RoomAsync(Actor actor, int id = 20) =>
        new GetRoomUsage(queries, database, roles, Guard(actor)).ExecuteAsync(id);

    [Fact]
    public async Task KeeperAsksAboutOwnEntriesWithoutGainingAccessToOffers()
    {
        Assert.NotNull(await EntryAsync(As(Librarian)));
        Assert.Equal((new UsageTarget(DictionaryKind.Unit, 7), "user-1", false), (queries.Target, queries.UserId, queries.UsageAccess!.HasAny));

        Assert.NotNull(await RoomAsync(As(Access.RoomKeeper)));
        Assert.Equal((UsageTarget.Location(20), false), (queries.Target, queries.UsageAccess!.HasAny));
    }

    [Fact]
    public async Task KeeperWhoDecidesOffersSeesThem()
    {
        Assert.NotNull(await RoomAsync(As("Decydujący")));
        Assert.True(queries.UsageAccess!.SeesEverything);
    }

    [Fact]
    public async Task UsageNeedsThePermissionOfItsPage()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() => EntryAsync(As(Access.RoomKeeper)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => RoomAsync(As(Librarian)));
    }

    [Fact]
    public async Task MissingEntryAndTemporaryPlaceAreNotSearched()
    {
        Assert.Null(await EntryAsync(As(Librarian), id: 8));
        Assert.Null(await EntryAsync(As(Librarian), kind: DictionaryKind.TargetGroup));
        Assert.Null(await RoomAsync(As(Access.RoomKeeper), id: 10));
        Assert.Null(queries.Target);
    }
}
