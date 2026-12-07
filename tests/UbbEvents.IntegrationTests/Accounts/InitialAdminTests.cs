using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Seeding;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class InitialAdminTests(DatabaseFixture fixture)
{
    private async Task<bool> ExistsAsync(string email)
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.Users.AnyAsync(u => u.Email == email);
    }

    private async Task<int> AccountsAsync()
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.Accounts.CountAsync();
    }

    [LocalDbFact]
    public async Task RejectedPasswordStopsTheStartOnlyWhenTheAdministratorIsRequired()
    {
        var email = TestUsers.NewEmail();
        var accounts = await AccountsAsync();
        await using var services = fixture.Build(email, "abc");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => StartupData.SeedAsync(services, requireAdmin: true));
        await StartupData.SeedAsync(services);

        Assert.Contains("InitialAdmin__Password", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", error.Message, StringComparison.Ordinal);
        Assert.False(await ExistsAsync(email));
        Assert.Equal(accounts, await AccountsAsync());
    }

    [LocalDbFact]
    public async Task AdministratorGetsBothRolesAndIsNotChangedLater()
    {
        var email = TestUsers.NewEmail();
        await using (var services = fixture.Build(email, "Admin123!test"))
        {
            await StartupData.SeedAsync(services, requireAdmin: true);
        }

        await using var later = fixture.Build(email, "abc");
        await StartupData.SeedAsync(later, requireAdmin: true);

        await using var scope = fixture.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = (await users.FindByEmailAsync(email))!;
        Assert.Equal([BuiltInRoles.Admin, BuiltInRoles.User], (await users.GetRolesAsync(admin)).Order());
        Assert.True(await users.CheckPasswordAsync(admin, "Admin123!test"));
        Assert.True((await users.DeleteAsync(admin)).Succeeded);
    }
}
