using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Globalization;
using System.Net;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;
using UbbEvents.Web.Formatting;
using UbbEvents.Web.Security;
using UbbEvents.Web.Security.BotProtection;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class AccountSignInTests(AppFactory factory)
{
    private const string Password = "Haslo-123456";

    private Task<ApplicationUser> CreateUserAsync(bool blocked = false) =>
        TestUsers.CreateAsync(factory.Services, "Ola", "Logująca", Password, confirmed: true, blocked: blocked);

    private static async Task<LoginResult> SignInAsync(AsyncServiceScope scope, string email, string password, IPAddress? address = null)
    {
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Connection.RemoteIpAddress = address ?? new IPAddress(Guid.NewGuid().ToByteArray());
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        return await scope.ServiceProvider.GetRequiredService<SignInWithPassword>().ExecuteAsync(email, password, remember: false);
    }

    [LocalDbFact]
    public async Task CorrectPasswordSignsInAndIsRecorded()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.Equal(LoginResult.SignedIn, await SignInAsync(scope, user.Email!, Password));

        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.NotNull((await db.Accounts.AsNoTracking().SingleAsync(a => a.Id == user.Id)).LastLoginAt);
        Assert.True(await db.AuditEntries.AnyAsync(e => e.EntityId == user.Id && e.Action == AuditAction.Login && e.UserId == user.Id));
    }

    [LocalDbFact]
    public async Task SessionCarriesTheAccountName()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext { RequestServices = scope.ServiceProvider };

        var principal = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync(user);

        Assert.Equal("Ola Logująca", AccountName.Of(principal));
        Assert.Equal("OL", AccountName.Initials(AccountName.Of(principal)));
    }

    [LocalDbFact]
    public async Task WrongPasswordsFromOnePlaceDoNotLockTheAccount()
    {
        var user = await CreateUserAsync();
        await using var scope = factory.Services.CreateAsyncScope();

        var attacker = new IPAddress(Guid.NewGuid().ToByteArray());
        var results = new List<LoginResult>();
        for (var i = 0; i < 4; i++)
        {
            results.Add(await SignInAsync(scope, user.Email!, "zle-haslo-000", attacker));
        }

        Assert.Equal(
            [LoginResult.Failed, LoginResult.Failed, LoginResult.Failed, LoginResult.CaptchaRequired], results);
        var place = new DefaultHttpContext();
        place.Connection.RemoteIpAddress = attacker;
        var failures = factory.Services.GetRequiredService<FailedLogins>();
        failures.Record(place, user.Email!);
        Assert.False(failures.LockedOut(place, user.Email!));
        failures.Record(place, user.Email!);

        Assert.Equal(LoginResult.LockedOut, await SignInAsync(scope, user.Email!, Password, attacker));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stored = (await users.FindByIdAsync(user.Id))!;
        Assert.Equal(0, await users.GetAccessFailedCountAsync(stored));
        Assert.False(await users.IsLockedOutAsync(stored));
        Assert.Equal(LoginResult.CaptchaRequired, await SignInAsync(scope, user.Email!, Password));
    }

    private async Task<CookieValidatePrincipalContext> ValidateOldSessionAsync(
        ApplicationUser user, AuthenticationProperties? properties = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        var principal = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync(user);
        var scheme = new AuthenticationScheme(IdentityConstants.ApplicationScheme, null, typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(principal, properties ?? new AuthenticationProperties { IssuedUtc = DateTimeOffset.UnixEpoch }, scheme.Name);
        var session = new CookieValidatePrincipalContext(context, scheme, new CookieAuthenticationOptions(), ticket);
        await SessionValidator.ValidateAsync(session);
        return session;
    }

    [LocalDbFact]
    public async Task SessionOfActiveAccountIsRefreshed()
    {
        var session = await ValidateOldSessionAsync(await CreateUserAsync());

        Assert.NotNull(session.Principal);
        Assert.True(session.ShouldRenew);
    }

    private AuthenticationProperties Remembered(TimeSpan ago)
    {
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var properties = new AuthenticationProperties
        {
            IsPersistent = true,
            IssuedUtc = DateTimeOffset.UnixEpoch,
            ExpiresUtc = now.AddDays(60),
        };
        properties.Items[SessionLimit.StartedKey] = (now - ago).ToString("O", CultureInfo.InvariantCulture);
        return properties;
    }

    [LocalDbFact]
    public async Task RememberedSessionEndsThirtyDaysAfterSigningIn()
    {
        var user = await CreateUserAsync();

        var valid = await ValidateOldSessionAsync(user, Remembered(TimeSpan.FromDays(30) - TimeSpan.FromHours(1)));
        var ended = await ValidateOldSessionAsync(user, Remembered(TimeSpan.FromDays(30)));

        Assert.NotNull(valid.Principal);
        Assert.True(valid.Properties.IsPersistent);
        Assert.Null(ended.Principal);
    }

    [LocalDbFact]
    public async Task SessionWithoutStartGetsOneAndIsRenewed()
    {
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var session = await ValidateOldSessionAsync(
            await CreateUserAsync(), new AuthenticationProperties { IssuedUtc = now.AddMinutes(1) });

        Assert.True(session.ShouldRenew);
        Assert.True(session.Properties.Items.ContainsKey(SessionLimit.StartedKey));
    }

    [LocalDbFact]
    public async Task AccountThatGetsPanelRoleIsNoLongerRemembered()
    {
        var user = await TestUsers.CreateAsync(
            factory.Services, "Ola", "Panelowa", Password, confirmed: true, roles: [BuiltInRoles.Admin]);

        var session = await ValidateOldSessionAsync(user, Remembered(TimeSpan.FromDays(2)));

        Assert.NotNull(session.Principal);
        Assert.False(session.Properties.IsPersistent);
        Assert.Equal(AccessChanges.SessionLifetime, session.Properties.ExpiresUtc - session.Properties.IssuedUtc);
    }

    private async Task<AuthenticationProperties> CookieOfAsync(ApplicationUser user, bool remember)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().SignInAsync(user, remember);

        var options = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var header = context.Response.Headers.SetCookie.Single(c => c!.StartsWith(options.Cookie.Name + "=", StringComparison.Ordinal))!;
        var value = header[(options.Cookie.Name!.Length + 1)..header.IndexOf(';', StringComparison.Ordinal)];
        var properties = options.TicketDataFormat.Unprotect(value)!.Properties;
        Assert.Equal(properties.IsPersistent, header.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        return properties;
    }

    [LocalDbFact]
    public async Task OnlyAccountsWithoutThePanelAreRemembered()
    {
        var person = await CreateUserAsync();
        var admin = await TestUsers.CreateAsync(
            factory.Services, "Ola", "Panelowa", Password, confirmed: true, roles: [BuiltInRoles.Admin]);

        var remembered = await CookieOfAsync(person, remember: true);
        var once = await CookieOfAsync(person, remember: false);
        var panel = await CookieOfAsync(admin, remember: true);

        Assert.True(remembered.IsPersistent);
        Assert.Equal(30, (remembered.ExpiresUtc - remembered.IssuedUtc)!.Value.TotalDays, 2);
        Assert.False(once.IsPersistent);
        Assert.Equal(8, (once.ExpiresUtc - once.IssuedUtc)!.Value.TotalHours, 2);
        Assert.False(panel.IsPersistent);
        Assert.Equal(8, (panel.ExpiresUtc - panel.IssuedUtc)!.Value.TotalHours, 2);
    }

    [LocalDbFact]
    public void SessionsAreCheckedAgainstTheAccountEveryMinute()
    {
        var options = factory.Services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(1), SessionValidator.CheckInterval);
        Assert.Equal(SessionValidator.CheckInterval, options.ValidationInterval);
    }

    [LocalDbFact]
    public async Task SessionOfBlockedAccountEnds()
    {
        var session = await ValidateOldSessionAsync(await CreateUserAsync(blocked: true));

        Assert.Null(session.Principal);
    }

    [LocalDbFact]
    public async Task BlockedAccountCannotSignIn()
    {
        var user = await CreateUserAsync(blocked: true);
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.Equal(LoginResult.Blocked, await SignInAsync(scope, user.Email!, Password));
    }

    [LocalDbFact]
    public async Task LoginPagesRenderOrRedirect()
    {
        var guest = factory.ClientFor();

        using var login = await guest.GetAsync("/Account/Login");
        using var denied = await guest.GetAsync("/Account/AccessDenied");
        using var code = await guest.GetAsync("/Account/LoginWith2fa");
        using var recovery = await guest.GetAsync("/Account/LoginWithRecoveryCode");

        Assert.All([login, denied], response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.All([code, recovery], response => Assert.EndsWith("/Account/Login", response.Headers.Location?.OriginalString, StringComparison.Ordinal));
    }
}