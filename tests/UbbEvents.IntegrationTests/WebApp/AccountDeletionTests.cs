using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class AccountDeletionTests(AppFactory factory)
{
    private const string Password = "Haslo-123456";

    private Task<ApplicationUser> CreateUserAsync() =>
        TestUsers.CreateAsync(factory.Services, "Ola", "Odchodząca", Password, confirmed: true, roles: BuiltInRoles.User);

    private static async Task<Result> DeleteAsync(AsyncServiceScope scope, string userId, string password)
    {
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        using (ActorContext.Use(new Actor(userId, [BuiltInRoles.User], HasTwoFactor: false)))
        {
            return await scope.ServiceProvider.GetRequiredService<DeleteOwnAccount>().ExecuteAsync(password);
        }
    }

    [LocalDbFact]
    public async Task AccountIsDeletedOnlyWithCorrectPassword()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var contexts = factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

        Assert.Equal(AppErrors.IncorrectPassword, (await DeleteAsync(scope, user.Id, "zle-haslo-000")).Error);
        await using (var db = await contexts.CreateDbContextAsync())
        {
            Assert.True(await db.Users.AnyAsync(u => u.Id == user.Id));
        }

        long consentId;
        await using (var db = await contexts.CreateDbContextAsync())
        {
            var clause = await db.PrivacyClauseVersions.OrderBy(v => v.Id).FirstAsync();
            var consent = Consent.ForRegistration(user.Id, clause.Id, TestClock.Now);
            db.Consents.Add(consent);
            await db.SaveChangesAsync();
            consentId = consent.Id;
        }

        Assert.True((await DeleteAsync(scope, user.Id, Password)).Succeeded);
        await using (var db = await contexts.CreateDbContextAsync())
        {
            Assert.False(await db.Users.AnyAsync(u => u.Id == user.Id));
            Assert.False(await db.Accounts.AnyAsync(a => a.Id == user.Id));

            Assert.Null((await db.Consents.SingleAsync(c => c.Id == consentId)).UserId);
        }
    }

    [LocalDbFact]
    public async Task DeletionPageRenders()
    {
        var user = await CreateUserAsync();

        using var page = await factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User])).GetAsync("/Account/Manage/DeletePersonalData");

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }
}
