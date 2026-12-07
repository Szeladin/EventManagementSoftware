using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;
using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class PageAccessTests(AppFactory factory)
{
    private const string Public = "public";
    private const string SignedIn = "signed";

    private static readonly Dictionary<string, string[]> Expected = new()
    {
        [Public] =
        [
            "/", "/privacy", "/dostepnosc", "/not-found", "/Error", "/wydarzenie/{EditionId:int}", "/program/zajecia/{OfferId:int}",
            "/program/sciezka/{PathId:int}", "/Account/AccessDenied", "/Account/ConfirmEmail", "/Account/ConfirmEmailChange",
            "/Account/ForgotPassword", "/Account/ForgotPasswordConfirmation", "/Account/InvalidPasswordReset", "/Account/InvalidUser",
            "/Account/Lockout", "/Account/Login", "/Account/LoginWith2fa", "/Account/LoginWithRecoveryCode", "/Account/Register",
            "/Account/RegisterConfirmation", "/Account/ResendEmailConfirmation", "/Account/ResetPassword",
            "/Account/ResetPasswordConfirmation",
        ],
        [SignedIn] =
        [
            "/offers", "/offers/new", "/offers/{Id:int}", "/offers/{Id:int}/edit", "/reservations", "/rezerwacja/{SlotId:int}",
            "/rezerwacja/sciezka/{PathId:int}", "/Account/Manage", "/Account/Manage/ChangePassword",
            "/Account/Manage/DeletePersonalData", "/Account/Manage/Disable2fa", "/Account/Manage/Email",
            "/Account/Manage/EnableAuthenticator", "/Account/Manage/GenerateRecoveryCodes", "/Account/Manage/PersonalData",
            "/Account/Manage/ResetAuthenticator", "/Account/Manage/TwoFactorAuthentication",
        ],
        [Policies.Panel] = ["/admin"],
        [Policies.Admin] =
            ["/admin/audit", "/admin/clauses", "/admin/roles", "/admin/roles/new", "/admin/roles/{Id}", "/admin/settings", "/admin/users", "/admin/users/{Id}"],
        [Policies.ReviewOffers] = ["/admin/offers", "/admin/offers/{Id:int}"],
        [Permissions.ManageDictionaries] = ["/admin/dictionaries", "/admin/dictionaries/{Slug}"],
        [Permissions.ManageEditions] = ["/admin/editions", "/admin/editions/{Id:int}", "/admin/editions/{Id:int}/{Tab}"],
        [Permissions.ManageEmails] = ["/admin/emails", "/admin/emails/{Code}"],
        [Permissions.ManageLocations] = ["/admin/locations", "/admin/locations/{BuildingId:int}"],
        [Permissions.ManageReservations] =
            ["/admin/reservations", "/admin/reservations/{SlotId:int}", "/admin/reservations/sciezka/{PathId:int}"],
        [Permissions.PlanSchedule] =
        [
            "/admin/schedule", "/admin/schedule/grid", "/admin/schedule/offers/{Id:int}", "/admin/schedule/paths",
            "/admin/schedule/paths/new", "/admin/schedule/paths/{Id:int}",
        ],
    };

    [GeneratedRegex(@"\{[^}:]+:int\}")]
    private static partial Regex NumberParameter();

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex TextParameter();

    private static string Address(string template) => TextParameter().Replace(NumberParameter().Replace(template, "1"), "x");

    private static string AccessOf(Type page) =>
        page.GetCustomAttribute<AllowAnonymousAttribute>() is not null
            ? Public
            : page.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).OfType<string>().SingleOrDefault() ?? SignedIn;

    private async Task<string> AnswerAsync(TestUser? user, string template)
    {
        using var response = await factory.ClientFor(user).GetAsync(Address(template));
        var location = response.Headers.Location;
        return location is { Query: var query } && query.Contains("ReturnUrl", StringComparison.Ordinal)
            ? location.AbsolutePath
            : (int)response.StatusCode < 500 && response.StatusCode != HttpStatusCode.Forbidden ? "open" : response.StatusCode.ToString();
    }

    private async Task<List<string>> WrongAsync(TestUser? user, string expected, IEnumerable<string> templates)
    {
        var wrong = new List<string>();
        foreach (var template in templates)
        {
            var answer = await AnswerAsync(user, template);
            if (!string.Equals(answer, expected, StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add($"{template}: {answer}");
            }
        }

        return wrong;
    }

    private static IEnumerable<string> Except(params string[] access) => Expected.Where(e => !access.Contains(e.Key)).SelectMany(e => e.Value);

    [Fact]
    public void EveryPageHasItsExpectedAccess()
    {
        var actual = typeof(UbbEvents.Web.ApplicationServices).Assembly.GetTypes()
            .SelectMany(page => page.GetCustomAttributes<RouteAttribute>().Select(route => $"{route.Template} = {AccessOf(page)}"))
            .Order();

        Assert.Equal(Expected.SelectMany(e => e.Value.Select(template => $"{template} = {e.Key}")).Order(), actual);
    }

    [LocalDbFact]
    public async Task GuestOpensOnlyPublicPages()
    {
        Assert.Empty(await WrongAsync(null, "open", Expected[Public]));
        Assert.Empty(await WrongAsync(null, "/Account/Login", Except(Public)));
    }

    [LocalDbFact]
    public async Task OrdinaryAccountOpensOnlyItsOwnPages()
    {
        var account = await TestUsers.CreateAsync(factory.Services, "Ola", "Zwykła", "Haslo-123456", confirmed: true, roles: BuiltInRoles.User);
        var user = new TestUser(account.Id, [BuiltInRoles.User]);

        Assert.Empty(await WrongAsync(user, "open", Expected[SignedIn]));
        Assert.Empty(await WrongAsync(user, "/Account/AccessDenied", Except(Public, SignedIn)));
    }

    [LocalDbFact]
    public async Task AdministratorOpensEveryPageOnlyWithTwoFactor()
    {
        var account = await TestUsers.CreateAsync(factory.Services, "Ada", "Admin", "Haslo-123456", confirmed: true, roles: BuiltInRoles.User);
        var admin = new TestUser(account.Id, [BuiltInRoles.User, BuiltInRoles.Admin], TwoFactor: true);

        Assert.Empty(await WrongAsync(admin, "open", Except()));
        Assert.Empty(await WrongAsync(admin with { TwoFactor = false }, "/Account/AccessDenied", Except(Public, SignedIn)));
    }

    [LocalDbFact]
    public async Task PanelPagesNeedExactlyTheirPermission()
    {
        foreach (var (access, pages) in Expected.Where(e => e.Key is not (Public or SignedIn or Policies.Panel)))
        {
            string[] permissions = access switch
            {
                Policies.Admin => [],
                Policies.ReviewOffers => [Permissions.RecommendOffers, Permissions.DecideOffers],
                _ => [access],
            };
            foreach (var permission in permissions)
            {
                var only = await TestRoles.CreateAsync(factory.Services, permission);
                Assert.Empty(await WrongAsync(new TestUser("only", [BuiltInRoles.User, only]), "open", pages.Append("/admin")));
            }

            var without = await TestRoles.WithoutAsync(factory.Services, permissions);
            Assert.Empty(await WrongAsync(new TestUser("without", [BuiltInRoles.User, without], TwoFactor: true), "/Account/AccessDenied", pages));
        }
    }
}
