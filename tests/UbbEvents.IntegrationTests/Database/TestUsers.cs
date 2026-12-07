using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.IntegrationTests.Database;

internal static class TestUsers
{
    public static string NewEmail() => $"{Guid.NewGuid():N}@test.local";

    public static ApplicationUser Add(AppDbContext db, string firstName, string lastName, string? email = null)
    {
        var user = New(email ?? NewEmail());
        db.Users.Add(user);
        db.Accounts.Add(Account.Register(user.Id, firstName, lastName, Language.Pl, TestData.Now));
        return user;
    }

    public static async Task<ApplicationUser> CreateAsync(
        IServiceProvider services,
        string firstName,
        string lastName,
        string? password = null,
        bool confirmed = false,
        bool blocked = false,
        params string[] roles)
    {
        var user = New(NewEmail());
        user.EmailConfirmed = confirmed;
        var account = Account.Register(user.Id, firstName, lastName, Language.Pl, TestData.Now);
        if (blocked)
        {
            account.Block("test-admin", isAdmin: false, anotherActiveAdminExists: true);
        }

        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Accounts.Add(account);
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var created = password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password);
        Assert.True(created.Succeeded);
        if (roles.Length > 0)
        {
            Assert.True((await users.AddToRolesAsync(user, roles)).Succeeded);
        }

        return user;
    }

    private static ApplicationUser New(string email) => new() { UserName = email, Email = email };
}