using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Web.Security;

public static class SessionValidator
{
    private const string AuthenticationMethodClaim = "amr";

    public static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (SessionLimit.HasEnded(context, services.GetRequiredService<TimeProvider>().GetUtcNow()))
        {
            context.RejectPrincipal();
            await services.GetRequiredService<SignInManager<ApplicationUser>>().SignOutAsync();
            return;
        }

        if (userId is not null
            && context.Properties.IssuedUtc is { } issuedAt
            && services.GetRequiredService<IAccessChanges>().IsStale(userId, issuedAt))
        {
            await RefreshAsync(context, userId);
            return;
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
    }

    public static void KeepAuthenticationMethod(ClaimsPrincipal? current, ClaimsPrincipal? refreshed)
    {
        if (current is null || refreshed?.Identity is not ClaimsIdentity identity || refreshed.HasClaim(c => c.Type == AuthenticationMethodClaim))
        {
            return;
        }

        identity.AddClaims(current.FindAll(AuthenticationMethodClaim).Select(c => new Claim(c.Type, c.Value)));
    }

    private static async Task RefreshAsync(CookieValidatePrincipalContext context, string userId)
    {
        var services = context.HttpContext.RequestServices;
        var users = services.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = services.GetRequiredService<SignInManager<ApplicationUser>>();
        var stampClaim = services.GetRequiredService<IOptions<IdentityOptions>>().Value.ClaimsIdentity.SecurityStampClaimType;

        var user = await users.FindByIdAsync(userId);
        if (user is null
            || await services.GetRequiredService<AppDbContext>().IsBlockedAsync(user.Id)
            || context.Principal!.FindFirstValue(stampClaim) != await users.GetSecurityStampAsync(user))
        {
            context.RejectPrincipal();
            await signIn.SignOutAsync();
            return;
        }

        var refreshed = await signIn.CreateUserPrincipalAsync(user);
        KeepAuthenticationMethod(context.Principal, refreshed);
        context.ReplacePrincipal(refreshed);
        await SessionLimit.ForgetPanelAccountAsync(services, refreshed, context.Properties);
        context.ShouldRenew = true;
    }
}