using System.Net;
using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class AuthorizationTests(AppFactory factory)
{
    private static readonly string[] AdminPages = ["/admin/users", "/admin/roles", "/admin/audit"];

    private static TestUser As(string role, bool twoFactor = false) => new(Guid.NewGuid().ToString(), [role], twoFactor);

    private async Task<HttpResponseMessage> GetAsync(TestUser? user, string path) => await factory.ClientFor(user).GetAsync(path);

    private async Task AssertRedirectAsync(TestUser? user, string path, string target)
    {
        using var response = await GetAsync(user, path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(target, response.Headers.Location?.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    private async Task AssertOpenAsync(TestUser? user, string path)
    {
        using var response = await GetAsync(user, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [LocalDbFact]
    public async Task PublicPagesAreOpenToGuests()
    {
        foreach (var path in new[] { "/", "/privacy", "/Account/Login", "/Account/Register" })
        {
            await AssertOpenAsync(null, path);
        }
    }

    [LocalDbFact]
    public async Task GuestIsSentToLogin()
    {
        foreach (var path in AdminPages.Append("/admin").Append("/Account/Manage"))
        {
            await AssertRedirectAsync(null, path, "/Account/Login");
        }
    }

    [LocalDbFact]
    public async Task UserWithoutPanelRoleIsDenied()
    {
        var user = As(BuiltInRoles.User);

        await AssertRedirectAsync(user, "/admin", "/Account/AccessDenied");
        await AssertRedirectAsync(user, "/admin/users", "/Account/AccessDenied");
    }

    [LocalDbFact]
    public async Task AdministrationRequiresTwoFactor()
    {
        foreach (var path in AdminPages)
        {
            await AssertRedirectAsync(As(BuiltInRoles.Admin), path, "/Account/AccessDenied");
            await AssertOpenAsync(As(BuiltInRoles.Admin, twoFactor: true), path);
        }
    }

    [LocalDbFact]
    public async Task CoordinatorSeesPanelButNotAdministration()
    {
        var coordinator = As(BuiltInRoles.Coordinator, twoFactor: true);

        await AssertOpenAsync(coordinator, "/admin");
        foreach (var path in AdminPages)
        {
            await AssertRedirectAsync(coordinator, path, "/Account/AccessDenied");
        }
    }
}