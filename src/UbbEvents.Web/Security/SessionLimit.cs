using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Accounts;

namespace UbbEvents.Web.Security;

public static class SessionLimit
{
    public const string StartedKey = ".ubb.started";

    public static async Task OnSigningInAsync(CookieSigningInContext context)
    {
        var services = context.HttpContext.RequestServices;
        var started = Start(context.Properties, services.GetRequiredService<TimeProvider>().GetUtcNow());
        await ForgetPanelAccountAsync(services, context.Principal, context.Properties);
        if (context.Properties.IsPersistent)
        {
            context.Properties.ExpiresUtc = started + AccessChanges.LongestSession;
        }
    }

    public static async Task ForgetPanelAccountAsync(IServiceProvider services, ClaimsPrincipal? principal, AuthenticationProperties properties)
    {
        if (!properties.IsPersistent)
        {
            return;
        }

        var roles = principal?.FindAll(ClaimTypes.Role).Select(c => c.Value) ?? [];
        var access = await services.GetRequiredService<IRoleAccessProvider>().GetAsync(roles);
        if (RoleAccess.HasPanelAccess(access, sessionHasTwoFactor: true))
        {
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            properties.IsPersistent = false;
            properties.IssuedUtc = now;
            properties.ExpiresUtc = now + AccessChanges.SessionLifetime;
        }
    }

    public static bool HasEnded(CookieValidatePrincipalContext context, DateTimeOffset now)
    {
        var known = context.Properties.Items.ContainsKey(StartedKey);
        var started = Start(context.Properties, now);
        context.ShouldRenew |= !known;
        return started + AccessChanges.LongestSession <= now;
    }

    private static DateTimeOffset Start(AuthenticationProperties properties, DateTimeOffset now)
    {
        if (properties.Items.TryGetValue(StartedKey, out var text)
            && DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var started))
        {
            return started;
        }

        properties.Items[StartedKey] = now.ToString("O", CultureInfo.InvariantCulture);
        return now;
    }
}
