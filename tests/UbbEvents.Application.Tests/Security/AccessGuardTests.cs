using UbbEvents.Application.Accounts;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Tests.Security;

public sealed class AccessGuardTests
{
    private readonly FakeDatabase database = new();

    private sealed class Undeclared;

    [Fact]
    public async Task PermissionComesFromRole()
    {
        var guard = Access.Guard(Access.Keeper);

        Assert.Equal(Access.Keeper, await guard.EnsureAsync<SaveBuilding>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => guard.EnsureAsync<SaveDictionaryEntry>());
    }

    [Fact]
    public async Task AdministrationNeedsAdminWithTwoFactor()
    {
        Assert.Equal(Access.Admin, await Access.Guard(Access.Admin).EnsureAsync<ListAccounts>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.Guard(Access.AdminWithoutTwoFactor).EnsureAsync<ListAccounts>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.Guard(Access.Keeper).EnsureAsync<ListAccounts>());
    }

    [Fact]
    public async Task GuestGetsOnlyAnonymousUseCases()
    {
        var guest = Access.Guard(null);

        Assert.Null(await guest.EnsureAsync<RegisterAccount>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => guest.EnsureAsync<UpdateProfile>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => guest.EnsureAsync<ListBuildings>());
    }

    [Fact]
    public async Task InternalUseCaseRunsOnlyAsSystem()
    {
        Assert.Null(await Access.System.EnsureAsync<RunRetention>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.Guard(null).EnsureAsync<RunRetention>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.Guard(Access.Admin).EnsureAsync<RunRetention>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.System.EnsureAsync<ListAccounts>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.System.EnsureAsync<UpdateProfile>());
    }

    [Fact]
    public async Task SignedInUseCaseGetsOwnAccountId()
    {
        Assert.Equal(Access.User.UserId, await Access.Guard(Access.User).SignedInAsync<UpdateProfile>());
        await Assert.ThrowsAsync<AccessDeniedException>(() => Access.Guard(null).SignedInAsync<UpdateProfile>());
    }

    [Fact]
    public async Task UseCaseWithoutDeclarationIsAnError()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Access.Guard(Access.Admin).EnsureAsync<Undeclared>());
    }

    [Fact]
    public async Task DeniedUseCaseSavesNothing()
    {
        var save = new SaveDictionaryEntry(database, Access.Guard(Access.User));

        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            save.ExecuteAsync(new DictionaryEntryInput(DictionaryKind.Unit, null, "Wydział", null, 1)));

        Assert.Equal(0, database.Saves);
        Assert.Empty(database.Dictionaries.Added);
    }

    [Fact]
    public async Task ActingAccountComesFromSession()
    {
        var directory = new FakeDirectory();
        var database = new FakeDatabase();
        directory.Add(Access.Admin.UserId, "Admin", "Użytkownik");
        database.Accounts.Add(Access.Admin.UserId);

        var result = await new SetAccountBlocked(directory, new FakeIdentity(), database, new FakeChanges(), Access.Guard(Access.Admin))
            .ExecuteAsync(new SetAccountBlockedInput(Access.Admin.UserId, Blocked: true));

        Assert.False(result.Succeeded);
        Assert.False(database.Accounts.Stored[Access.Admin.UserId].IsBlocked);
    }
}
