using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class RegistrationTests(DatabaseFixture fixture)
{
    private const string Password = "Haslo-123456";

    private static Account NewAccount() => Account.Register(Guid.NewGuid().ToString(), "Anna", "Nowak", Language.Pl, TestClock.Now);

    private static Func<string, Task<EmailMessage>> Confirmation(string email) =>
        token => Task.FromResult(new EmailMessage(email, "Anna Nowak", "Potwierdzenie", token, token));

    private async Task<AppDbContext> FreshDbAsync() =>
        await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    [LocalDbFact]
    public async Task NewAccountGetsUserRoleAndConsentToClauseInForce()
    {
        var account = NewAccount();
        await using var scope = fixture.Services.CreateAsyncScope();
        var clause = await scope.ServiceProvider.GetRequiredService<GetCurrentClause>().ExecuteAsync();
        var email = TestUsers.NewEmail();

        var result = await scope.ServiceProvider.GetRequiredService<IAccountIdentity>().RegisterAsync(
            account, email, Password, BuiltInRoles.User, Consent.ForRegistration(account.Id, clause!.Id, TestClock.Now), Confirmation(email));

        Assert.True(result.Succeeded);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Equal([BuiltInRoles.User], await users.GetRolesAsync((await users.FindByIdAsync(account.Id))!));
        await using var db = await FreshDbAsync();
        var consent = await db.Consents.SingleAsync(c => c.UserId == account.Id);
        Assert.Equal((clause.Id, ConsentContext.Registration), (consent.ClauseVersionId, consent.Context));
        var stored = await db.Accounts.SingleAsync(a => a.Id == account.Id);
        Assert.Equal(("Anna", "Nowak", Language.Pl, false), (stored.FirstName, stored.LastName, stored.Language, stored.IsBlocked));
    }

    [LocalDbFact]
    public async Task TakenEmailLeavesNoAccountBehind()
    {
        var (first, second, third) = (NewAccount(), NewAccount(), NewAccount());
        var email = TestUsers.NewEmail();
        await using var scope = fixture.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();
        Assert.True((await identity.RegisterAsync(first, email, Password, BuiltInRoles.User, null, Confirmation(email))).Succeeded);

        var result = await identity.RegisterAsync(second, email, Password, BuiltInRoles.User, null, Confirmation(email));
        var other = TestUsers.NewEmail();
        Assert.True((await identity.RegisterAsync(third, other, Password, BuiltInRoles.User, null, Confirmation(other))).Succeeded);

        Assert.Equal([AppErrors.EmailTaken], result.Errors);
        await using var db = await FreshDbAsync();
        Assert.False(await db.Accounts.AnyAsync(a => a.Id == second.Id));
        Assert.Equal(2, await db.Accounts.CountAsync(a => a.Id == first.Id || a.Id == third.Id));
        Assert.Equal(1, await db.OutgoingEmails.CountAsync(e => e.To == email));
    }

    [LocalDbFact]
    public async Task FailedConsentRollsBackAccountAndRole()
    {
        var account = NewAccount();
        var email = TestUsers.NewEmail();
        await using var scope = fixture.Services.CreateAsyncScope();

        var result = await scope.ServiceProvider.GetRequiredService<IAccountIdentity>().RegisterAsync(
            account, email, Password, BuiltInRoles.User, Consent.ForRegistration(account.Id, int.MaxValue, TestClock.Now), Confirmation(email));

        Assert.Equal([AppErrors.RegistrationFailed], result.Errors);
        await AssertNothingLeftAsync(account, email);
    }

    [LocalDbFact]
    public async Task ConfirmationEmailIsQueuedWithAWorkingToken()
    {
        var account = NewAccount();
        var email = TestUsers.NewEmail();
        await using var scope = fixture.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();

        Assert.True((await identity.RegisterAsync(account, email, Password, BuiltInRoles.User, null, Confirmation(email))).Succeeded);

        await using var db = await FreshDbAsync();
        var queued = await db.OutgoingEmails.SingleAsync(e => e.To == email);
        Assert.Equal(("Potwierdzenie", "Anna Nowak"), (queued.Subject, queued.ToName));
        Assert.True((await identity.ConfirmEmailAsync(account.Id, queued.HtmlBody)).Succeeded);
    }

    [LocalDbFact]
    public async Task FailedConfirmationEmailLeavesNoAccount()
    {
        var account = NewAccount();
        var email = TestUsers.NewEmail();
        await using var scope = fixture.Services.CreateAsyncScope();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IAccountIdentity>().RegisterAsync(
                account, email, Password, BuiltInRoles.User, null, _ => throw new InvalidOperationException()));

        await AssertNothingLeftAsync(account, email);
    }

    private async Task AssertNothingLeftAsync(Account account, string email)
    {
        await using var db = await FreshDbAsync();
        Assert.False(await db.OutgoingEmails.AnyAsync(e => e.To == email));
        Assert.False(await db.Users.AnyAsync(u => u.Id == account.Id));
        Assert.False(await db.Accounts.AnyAsync(a => a.Id == account.Id));
        Assert.False(await db.UserRoles.AnyAsync(r => r.UserId == account.Id));
        Assert.False(await db.Consents.AnyAsync(c => c.UserId == account.Id));
    }
}