using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure;
using UbbEvents.Infrastructure.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Seeding;
using UbbEvents.Web;
using UbbEvents.Web.Components;
using UbbEvents.Web.Components.Account;
using UbbEvents.Web.Components.Pages.Programme;
using UbbEvents.Web.Components.Pages.Reservations;
using UbbEvents.Web.Exports;
using UbbEvents.Web.Components.Layout;
using UbbEvents.Web.Hosting;
using UbbEvents.Web.Identity;
using UbbEvents.Web.Images;
using UbbEvents.Web.Notifications;
using UbbEvents.Web.Security;
using UbbEvents.Web.Security.BotProtection;

var builder = WebApplication.CreateBuilder(args);
DeploymentSetup.CheckSettings(builder.Configuration, builder.Environment);
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = true;
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = builder.Configuration.GetValue("Password:RequiredLength", 10);
    options.Lockout.MaxFailedAccessAttempts = builder.Configuration.GetValue("AccountLockout:MaxFailedAttempts", 5);
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(builder.Configuration.GetValue("AccountLockout:Minutes", 3));
    options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
})
    .AddRoles<ApplicationRole>()
    .AddClaimsPrincipalFactory<AccountClaimsFactory>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddErrorDescriber<LocalizedIdentityErrorDescriber>()
    .AddSignInManager<AppSignInManager>()
    .AddDefaultTokenProviders();

builder.Services.AddScoped<HtmlRenderer>();
builder.Services.AddScoped<IEmailComposer, ActionEmailBuilder>();
builder.Services.AddSingleton<AppLinks>();
builder.Services.AddSingleton<ProgramLiveCache>();
builder.Services.AddSingleton(provider => ActivatorUtilities.CreateInstance<PlacesStream>(provider));
builder.Services.AddSingleton<ReservationAttempts>();
builder.Services.AddScoped<IAccountLinks, AccountLinks>();
builder.Services.AddScoped<IOfferLinks, OfferLinks>();
builder.Services.AddScoped<IReservationLinks, ReservationLinks>();
builder.Services.AddScoped<ISessionSignIn, SessionSignIn>();
builder.Services.AddScoped<IdentityMessages>();
builder.Services.AddBotProtection(builder.Configuration);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.ExpireTimeSpan = AccessChanges.SessionLifetime;
    options.SlidingExpiration = true;
    LoginCookie.Configure(options.Cookie, builder.Environment);
    options.Events.OnValidatePrincipal = SessionValidator.ValidateAsync;
    options.Events.OnSigningIn = SessionLimit.OnSigningInAsync;
});
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = SessionValidator.CheckInterval;
    options.OnRefreshingPrincipal = context =>
    {
        SessionValidator.KeepAuthenticationMethod(context.CurrentPrincipal, context.NewPrincipal);
        return Task.CompletedTask;
    };
});
Policies.Configure(builder.Services.AddAuthorizationBuilder());
builder.Services.AddSingleton<IAuthorizationHandler, AccessHandler>();
builder.Services.AddScoped<CircuitHandler, ActorCircuitHandler>();
builder.Services.AddScoped<ConnectionTracker>();
builder.Services.AddScoped<ProgramLink>();
builder.Services.AddScoped<CircuitHandler>(provider => provider.GetRequiredService<ConnectionTracker>());

builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always;
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
    options.Secure = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddReverseProxy(builder.Configuration);
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});
builder.Services.AddHostRestriction(builder.Configuration, builder.Environment);
builder.Services.AddHttpsPort(builder.Configuration, builder.Environment);
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
var app = builder.Build();

await StartupData.SeedAsync(app.Services, requireAdmin: !app.Environment.IsDevelopment());
if (DemoDataSwitch.IsOn(app.Environment, app.Configuration))
{
    await StartupData.SeedDemoAsync(app.Services);
}
app.UseReverseProxy();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsOutsideHealth();
app.UseSecurityHeaders();
app.UseCookiePolicy();

var cultures = new[] { "pl", "en" };
var localization = new RequestLocalizationOptions()
    .SetDefaultCulture("pl")
    .AddSupportedCultures(cultures)
    .AddSupportedUICultures(cultures);
localization.RequestCultureProviders.Remove(
    localization.RequestCultureProviders.OfType<AcceptLanguageHeaderRequestCultureProvider>().Single());
app.UseRequestLocalization(localization);
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseActorContext();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapFallback("{**path}", () => Results.NotFound()).AllowAnonymous();

app.MapAdditionalIdentityEndpoints();
app.MapHealth();
app.MapImages();
app.MapProgramLive();
app.MapReservationCalendar();
app.MapExports();
app.MapGet("/culture/set", async (
    string culture, string? redirectUri, HttpContext http, TimeProvider time, SetAccountLanguage setLanguage) =>
{
    if (culture is "pl" or "en")
    {
        http.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
            new CookieOptions { Expires = time.GetUtcNow().AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax });

        if (http.User.UserId() is not null)
        {
            await setLanguage.ExecuteAsync(culture == "en" ? Language.En : Language.Pl, http.RequestAborted);
        }
    }

    return Results.LocalRedirect(LocalUrl.Safe(redirectUri));
}).AllowAnonymous();

app.MapGet(CookieNotice.DismissPath, (string? redirectUri, HttpContext http, TimeProvider time) =>
{
    http.Response.Cookies.Append(
        CookieNotice.CookieName,
        "1",
        new CookieOptions { Expires = time.GetUtcNow().AddYears(1), IsEssential = true, SameSite = SameSiteMode.Lax });
    return Results.LocalRedirect(LocalUrl.Safe(redirectUri));
}).AllowAnonymous();

app.Run();
