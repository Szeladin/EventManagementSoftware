using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class AccountIdentityTests(DatabaseFixture fixture)
{
    private async Task<Account> StoredAsync(string userId)
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == userId);
    }

    [LocalDbFact]
    public async Task ProfileJoinsAccountWithLoginData()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak", confirmed: true);
        await using var scope = fixture.Services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IAccountIdentity>();

        var byId = await identity.FindAsync(user.Id);
        var byEmail = await identity.FindByEmailAsync(user.Email!);

        Assert.Equal(new AccountProfile(user.Id, user.Email!, "Ewa", "Nowak", Language.Pl, EmailConfirmed: true), byId);
        Assert.Equal(byId, byEmail);
    }

    [LocalDbFact]
    public async Task LongLivedScopeSeesChangesMadeElsewhere()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak");
        await using var circuit = fixture.Services.CreateAsyncScope();
        var identity = circuit.ServiceProvider.GetRequiredService<IAccountIdentity>();
        Assert.Equal(user.Email, (await identity.FindAsync(user.Id))!.Email);

        var changed = $"zmiana-{Guid.NewGuid():N}@test.local";
        await using (var other = fixture.Services.CreateAsyncScope())
        {
            var users = other.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.SetEmailAsync((await users.FindByIdAsync(user.Id))!, changed)).Succeeded);
        }

        Assert.Equal(changed, (await identity.FindAsync(user.Id))!.Email);
        await identity.RevokeSessionsAsync(user.Id);
    }

    [LocalDbFact]
    public async Task EmailAndLoginChangeTogether()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak", confirmed: true);
        var identity = fixture.Services.GetRequiredService<IAccountIdentity>();
        var email = TestUsers.NewEmail();
        var token = await identity.CreateEmailChangeTokenAsync(user.Id, email);

        Assert.True((await identity.ChangeEmailAsync(user.Id, email, token)).Succeeded);

        Assert.Equal((email, email), await LoginDataAsync(user.Id));
        Assert.Equal([AppErrors.NotFound], (await identity.ChangeEmailAsync("nieznane", email, token)).Errors);
    }

    [LocalDbFact]
    public async Task FailedLoginChangeLeavesTheOldEmail()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak", confirmed: true);
        var other = await TestUsers.CreateAsync(fixture.Services, "Ola", "Nowak", confirmed: true);
        var identity = fixture.Services.GetRequiredService<IAccountIdentity>();
        var email = TestUsers.NewEmail();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.SetUserNameAsync((await users.FindByIdAsync(other.Id))!, email)).Succeeded);
        }

        var token = await identity.CreateEmailChangeTokenAsync(user.Id, email);
        var result = await identity.ChangeEmailAsync(user.Id, email, token);

        Assert.Equal([AppErrors.EmailTaken], result.Errors);
        Assert.Equal((user.Email, user.UserName), await LoginDataAsync(user.Id));
    }

    private async Task<(string? Email, string? UserName)> LoginDataAsync(string userId)
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
        return (user.Email, user.UserName);
    }

    [LocalDbFact]
    public async Task AccountChangedInUnitOfWorkIsSaved()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak");
        await using (var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync())
        {
            var account = (await work.Accounts.FindAsync(user.Id))!;
            account.Rename("Joanna", "Kowal");
            account.ChangeLanguage(Language.En);
            Assert.True((await work.SaveAsync()).Succeeded);
        }

        var stored = await StoredAsync(user.Id);
        Assert.Equal(("Joanna", "Kowal", Language.En), (stored.FirstName, stored.LastName, stored.Language));
    }

    [LocalDbFact]
    public async Task RevokingSessionsChangesSecurityStamp()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Nowak");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountIdentity>().RevokeSessionsAsync(user.Id);
        }

        await using var fresh = fixture.Services.CreateAsyncScope();
        var stored = await fresh.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(user.Id);
        Assert.NotEqual(user.SecurityStamp, stored!.SecurityStamp);
    }

    [LocalDbFact]
    public async Task UnknownAccountIsNotFound()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        await using var work = await fixture.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync();

        Assert.Null(await scope.ServiceProvider.GetRequiredService<IAccountIdentity>().FindAsync("brak-konta"));
        Assert.Null(await work.Accounts.FindAsync("brak-konta"));
    }
}
