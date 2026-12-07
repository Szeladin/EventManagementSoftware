using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class AccountReadTests
{
    private readonly FakeDirectory directory = new();
    private readonly FakeIdentity identity = new();
    private readonly FakeSession session = new();
    private readonly FakeDatabase database = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 6, 1, 10, 0, 0, TimeSpan.Zero));

    private GetAccount Account(AccessGuard guard) => new(directory, database, guard, time);

    [Fact]
    public async Task AdministratorReadsAccountAndRoles()
    {
        var anna = directory.Add("anna", BuiltInRoles.User);
        var admin = Access.Guard(Access.Admin);

        Assert.Same(anna, await Account(admin).ExecuteAsync("anna"));
        Assert.Null(await Account(admin).ExecuteAsync("nikt"));
        Assert.Equal("Opiekun sal", (await new GetRole(directory, admin).ExecuteAsync("custom-id"))!.Name);
        Assert.Null(await new GetRole(directory, admin).ExecuteAsync("nie-ma"));
        Assert.Equal(directory.Roles, await new ListRoles(directory, admin).ExecuteAsync());
    }

    [Fact]
    public async Task ReadingAnAccountIsRecordedOnceForItsAuthor()
    {
        directory.Add("anna", BuiltInRoles.User);
        var admin = Access.Guard(Access.Admin);

        await Account(admin).ExecuteAsync("nikt");
        Assert.NotNull(await Account(admin).ExecuteAsync("anna", recordRead: false));
        Assert.Empty(database.AuditLog.Entries);

        await Account(admin).ExecuteAsync("anna");

        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal(
            (Access.Admin.UserId, AuditAction.ReadPersonalData, AuditEntities.Account, "anna", time.GetUtcNow()),
            (entry.UserId, entry.Action, entry.EntityType, entry.EntityId, entry.At));
        Assert.Null(entry.Changes);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task WithoutTheJournalEntryThereIsNoAccount()
    {
        directory.Add("anna", BuiltInRoles.User);
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Account(Access.Guard(Access.Admin)).ExecuteAsync("anna"));
    }

    [Fact]
    public async Task AccountsAndRolesAreOnlyForAdministratorWithTwoFactor()
    {
        foreach (var actor in new[] { Access.AdminWithoutTwoFactor, Access.Keeper, Access.User })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => Account(Access.Guard(actor)).ExecuteAsync("anna"));
            await Assert.ThrowsAsync<AccessDeniedException>(() => new GetRole(directory, Access.Guard(actor)).ExecuteAsync("custom-id"));
            await Assert.ThrowsAsync<AccessDeniedException>(() => new ListRoles(directory, Access.Guard(actor)).ExecuteAsync());
        }

        Assert.Empty(database.AuditLog.Entries);
    }

    [Fact]
    public async Task ProfileIsTheOneOfTheSession()
    {
        identity.Add("u1");
        var own = identity.Add("u2");

        Assert.Same(own, await new GetProfile(identity, Access.As("u2")).ExecuteAsync());
        Assert.Null(await new GetProfile(identity, Access.As("usunięte")).ExecuteAsync());
        await Assert.ThrowsAsync<AccessDeniedException>(() => new GetProfile(identity, Access.Guard(null)).ExecuteAsync());
    }

    [Fact]
    public async Task SecondStepIsPendingOnlyAfterThePassword()
    {
        var check = new CheckPendingTwoFactorLogin(session);

        Assert.False(await check.ExecuteAsync());
        session.Pending = "u1";
        Assert.True(await check.ExecuteAsync());
    }
}
