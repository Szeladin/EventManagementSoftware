using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.RegularExpressions;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class ConfigurationPagesTests(AppFactory factory)
{
    private static readonly string[] DictionaryPages =
        ["/admin/dictionaries", "/admin/dictionaries/units", "/admin/dictionaries/activity-types", "/admin/dictionaries/equipment-types"];

    private static readonly string[] LocationPages = ["/admin/locations", "/admin/locations/1"];

    private static readonly string[] EmailPages = ["/admin/emails", "/admin/emails/ReservationConfirmed"];

    private static readonly string[] EditionPages = ["/admin/editions", "/admin/editions/1", "/admin/editions/1/events", "/admin/editions/1/windows", "/admin/editions/1/places", "/admin/editions/1/reservations", "/admin/settings"];
    private static TestUser As(params string[] roles) => new(Guid.NewGuid().ToString(), roles, TwoFactor: true);

    private async Task<HttpStatusCode> StatusAsync(TestUser? user, string path)
    {
        using var response = await factory.ClientFor(user).GetAsync(path);
        return response.StatusCode;
    }

    private async Task<string?> RedirectAsync(TestUser? user, string path)
    {
        using var response = await factory.ClientFor(user).GetAsync(path);
        return response.StatusCode == HttpStatusCode.Redirect ? response.Headers.Location?.AbsolutePath : null;
    }

    private async Task<string> RoleWithAsync(string permission)
    {
        var name = $"Opiekun {Guid.NewGuid().ToString("N")[..6]}";
        await using var scope = factory.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var result = await scope.ServiceProvider.GetRequiredService<SaveRole>()
            .ExecuteAsync(new SaveRoleInput(null, new RoleDefinition(name, null, false, false, [permission])));
        Assert.True(result.Succeeded);
        return name;
    }

    [GeneratedRegex("<summary class=\"panel-nav__title\"[^>]*>\\s*<span[^>]*>([^<]+)</span>")]
    private static partial Regex MenuTitle();

    private async Task<(List<string> Titles, string Page)> MenuAsync(TestUser user)
    {
        var page = WebUtility.HtmlDecode(await factory.ClientFor(user).GetStringAsync("/admin"));
        return ([.. MenuTitle().Matches(page).Select(m => m.Groups[1].Value)], page);
    }

    [LocalDbFact]
    public async Task MenuAndDashboardShowOnlyGroupsWithAvailablePages()
    {
        var admin = await MenuAsync(As(BuiltInRoles.Admin));
        var keeper = await MenuAsync(As(await RoleWithAsync(Permissions.ManageLocations)));

        Assert.Equal(["Wydarzenia", "Konfiguracja", "Użytkownicy", "System", "Moje konto"], admin.Titles);
        Assert.Equal(["Konfiguracja", "Moje konto"], keeper.Titles);
        Assert.Contains("id=\"group-Events\"", admin.Page, StringComparison.Ordinal);
        Assert.Contains("href=\"admin/locations\"", keeper.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"admin/dictionaries\"", keeper.Page, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"group-Events\"", keeper.Page, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task GuestIsSentToLogin()
    {
        foreach (var path in DictionaryPages.Concat(LocationPages).Concat(EditionPages).Concat(EmailPages))
        {
            Assert.Equal("/Account/Login", await RedirectAsync(null, path));
        }
    }

    [LocalDbFact]
    public async Task AdministratorOpensBothPages()
    {
        foreach (var path in DictionaryPages.Concat(LocationPages).Concat(EditionPages).Concat(EmailPages))
        {
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(As(BuiltInRoles.Admin), path));
        }
    }

    [LocalDbFact]
    public async Task CoordinatorIsDenied()
    {
        foreach (var path in DictionaryPages.Concat(LocationPages).Concat(EditionPages).Concat(EmailPages))
        {
            Assert.Equal("/Account/AccessDenied", await RedirectAsync(As(BuiltInRoles.Coordinator), path));
        }
    }

    [LocalDbFact]
    public async Task OwnRoleOpensOnlyItsPage()
    {
        var keeper = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User, await RoleWithAsync(Permissions.ManageDictionaries)]);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(keeper, "/admin"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(keeper, "/admin/dictionaries/target-groups"));
        Assert.Equal("/Account/AccessDenied", await RedirectAsync(keeper, "/admin/locations"));
        Assert.Equal("/Account/AccessDenied", await RedirectAsync(keeper, "/admin/users"));
    }

    [LocalDbFact]
    public async Task EditionEditorDoesNotOpenGlobalSettings()
    {
        var editor = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User, await RoleWithAsync(Permissions.ManageEditions)]);

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(editor, "/admin/editions/1/windows"));
        Assert.Equal("/Account/AccessDenied", await RedirectAsync(editor, "/admin/settings"));
    }

    [LocalDbFact]
    public async Task EmailEditorOpensOnlyEmailPages()
    {
        var editor = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User, await RoleWithAsync(Permissions.ManageEmails)]);

        foreach (var path in EmailPages)
        {
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(editor, path));
        }

        Assert.Equal("/Account/AccessDenied", await RedirectAsync(editor, "/admin/settings"));
    }
}
