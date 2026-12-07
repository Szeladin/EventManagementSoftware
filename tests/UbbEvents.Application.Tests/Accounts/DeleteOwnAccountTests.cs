using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class DeleteOwnAccountTests
{
    private readonly FakeIdentity identity = new();
    private readonly FakeDirectory directory = new();
    private readonly FakeChanges changes = new();
    private readonly FakeSession session = new();

    private Task<Result> DeleteAsync(string userId, string password = "Haslo-123456") =>
        new DeleteOwnAccount(identity, directory, new AccountDeletionPolicy(directory), changes, session, Access.As(userId))
            .ExecuteAsync(password);

    private void AddAccount(string id, params string[] roles)
    {
        identity.Add(id, password: "Haslo-123456");
        directory.Add(id, [BuiltInRoles.User, .. roles]);
    }

    [Fact]
    public async Task AccountIsDeletedAndSessionsEnded()
    {
        AddAccount("u1");

        Assert.True((await DeleteAsync("u1")).Succeeded);

        Assert.Equal(["u1"], identity.Deleted);
        Assert.Equal([("u1", true)], changes.Users);
        Assert.Equal(1, session.SignedOut);
    }

    [Fact]
    public async Task WrongPasswordDeletesNothing()
    {
        AddAccount("u1");

        Assert.Equal(AppErrors.IncorrectPassword, (await DeleteAsync("u1", "zle")).Error);

        Assert.Empty(identity.Deleted);
        Assert.Equal(0, session.SignedOut);
    }

    [Fact]
    public async Task LastAdministratorCannotDeleteOwnAccount()
    {
        AddAccount("admin", BuiltInRoles.Admin);

        Assert.Equal(DomainErrors.LastAdministrator, (await DeleteAsync("admin")).Error);
        Assert.Empty(identity.Deleted);

        directory.Add("admin2", BuiltInRoles.Admin);
        Assert.True((await DeleteAsync("admin")).Succeeded);
        Assert.True(directory.CheckedUnderLock);
        Assert.Equal((2, false), (directory.AdminLocks, directory.AdminLockHeld));
    }
}
