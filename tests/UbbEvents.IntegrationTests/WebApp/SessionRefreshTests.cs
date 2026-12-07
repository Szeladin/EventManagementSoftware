using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class SessionRefreshTests(AppFactory factory)
{
    private Task<ApplicationUser> CreateUserAsync() =>
        TestUsers.CreateAsync(factory.Services, "Ola", "Sesyjna", "Haslo-123456", confirmed: true);

    private static CookieAuthenticationOptions CookieOptions(IServiceProvider services) =>
        services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);

    private async Task<string> LoginCookieAsync(string userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!;
        await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().SignInAsync(user, isPersistent: false);
        var name = CookieOptions(scope.ServiceProvider).Cookie.Name!;
        var header = http.Response.Headers.SetCookie.Single(c => c!.StartsWith(name + "=", StringComparison.Ordinal))!;
        return header[..header.IndexOf(';', StringComparison.Ordinal)];
    }

    private static DefaultHttpContext SignedInRequest(IServiceProvider services, string cookie)
    {
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Headers.Cookie = cookie;
        services.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
        return http;
    }

    private static async Task SignedInAsAsync(HttpContext http, string userId) =>
        Assert.Equal(userId, (await http.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Principal?.FindFirstValue(ClaimTypes.NameIdentifier));

    private async Task<ClaimsPrincipal> CookieAfterAsync(
        string userId, Func<IAccountIdentity, Task> change, Func<ISessionSignIn, Task> renew)
    {
        var cookie = await LoginCookieAsync(userId);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var http = SignedInRequest(services, cookie);
        await SignedInAsAsync(http, userId);

        await change(services.GetRequiredService<IAccountIdentity>());
        await renew(services.GetRequiredService<ISessionSignIn>());

        var options = CookieOptions(services);
        var header = http.Response.Headers.SetCookie.Single(c => c!.StartsWith(options.Cookie.Name + "=", StringComparison.Ordinal))!;
        return options.TicketDataFormat.Unprotect(header[(options.Cookie.Name!.Length + 1)..header.IndexOf(';', StringComparison.Ordinal)])!.Principal;
    }

    private async Task<string> StoredStampAsync(string userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!.SecurityStamp!;
    }

    private string? StampOf(ClaimsPrincipal principal) => principal.FindFirstValue(
        factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType);

    [LocalDbFact]
    public async Task RenewedSessionHasTheCurrentStamp()
    {
        var user = await CreateUserAsync();

        var principal = await CookieAfterAsync(user.Id, i => i.RevokeSessionsAsync(user.Id), s => s.RefreshAsync(user.Id));

        Assert.NotEqual(user.SecurityStamp, StampOf(principal));
        Assert.Equal(await StoredStampAsync(user.Id), StampOf(principal));
        Assert.Equal(user.Id, principal.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    private sealed class RecordingResponse : HttpResponseFeature
    {
        public List<Func<Task>> Completed { get; } = [];

        public override void OnCompleted(Func<object, Task> callback, object state) => Completed.Add(() => callback(state));
    }

    [LocalDbFact]
    public async Task OtherSessionsAreEndedAtOnceButAfterTheNewCookieIsSent()
    {
        var user = await CreateUserAsync();
        var cookie = await LoginCookieAsync(user.Id);
        var changes = factory.Services.GetRequiredService<IAccessChanges>();
        var ended = new List<(string, bool)>();
        void Record(string id, bool end) => ended.Add((id, end));
        changes.UserChanged += Record;
        try
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var response = new RecordingResponse();
            var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            http.Features.Set<IHttpResponseFeature>(response);
            http.Request.Headers.Cookie = cookie;
            scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
            await SignedInAsAsync(http, user.Id);

            await scope.ServiceProvider.GetRequiredService<ISessionSignIn>().KeepOnlyThisAsync(user.Id);
            Assert.DoesNotContain((user.Id, true), ended);
            Assert.NotEqual(0, response.Headers.SetCookie.Count);

            foreach (var callback in response.Completed)
            {
                await callback();
            }

            Assert.Contains((user.Id, true), ended);
            Assert.True(changes.IsStale(user.Id, factory.Services.GetRequiredService<TimeProvider>().GetUtcNow()));
        }
        finally
        {
            changes.UserChanged -= Record;
        }
    }

    [LocalDbFact]
    public async Task SessionOfAnotherAccountIsNotReplaced()
    {
        var owner = await CreateUserAsync();
        var other = await CreateUserAsync();
        var cookie = await LoginCookieAsync(owner.Id);
        await using var scope = factory.Services.CreateAsyncScope();
        var http = SignedInRequest(scope.ServiceProvider, cookie);
        await SignedInAsAsync(http, owner.Id);
        var session = scope.ServiceProvider.GetRequiredService<ISessionSignIn>();

        await session.RefreshAsync(other.Id);
        await session.MarkTwoFactorAsync(other.Id);

        Assert.Equal(0, http.Response.Headers.SetCookie.Count);
    }

    [LocalDbFact]
    public async Task SessionMarkedWithTwoFactorHasTheCurrentStamp()
    {
        var user = await CreateUserAsync();

        var principal = await CookieAfterAsync(
            user.Id, i => i.SetTwoFactorEnabledAsync(user.Id, true), s => s.MarkTwoFactorAsync(user.Id));

        Assert.Equal(await StoredStampAsync(user.Id), StampOf(principal));
        Assert.True(principal.HasClaim("amr", "mfa"));
    }
}
