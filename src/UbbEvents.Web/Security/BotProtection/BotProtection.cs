using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.HttpResults;
using UbbEvents.Application.Accounts;
using UbbEvents.Web.Components.Pages;

namespace UbbEvents.Web.Security.BotProtection;

public interface IBotProtection
{
    bool IsHoneypotFilled(HttpContext context);

    Task<bool> ValidateAsync(HttpContext context);
}

public sealed class BotProtectionService(IRecaptchaVerifier recaptcha) : IBotProtection
{
    public const string HoneypotFieldName = "ubb_hp_contact";
    public const string RecaptchaFieldName = "g-recaptcha-response";

    public bool IsHoneypotFilled(HttpContext context) =>
        context.Request.HasFormContentType && !string.IsNullOrEmpty(context.Request.Form[HoneypotFieldName]);

    public async Task<bool> ValidateAsync(HttpContext context)
    {
        if (!context.Request.HasFormContentType || IsHoneypotFilled(context))
        {
            return false;
        }

        var token = context.Request.Form[RecaptchaFieldName].ToString();
        return await recaptcha.VerifyAsync(token, context.Connection.RemoteIpAddress?.ToString(), context.RequestAborted);
    }
}

public static class BotProtectionSetup
{
    public static IServiceCollection AddBotProtection(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RecaptchaOptions>(configuration.GetSection(RecaptchaOptions.SectionName));
        services.AddHttpClient<IRecaptchaVerifier, RecaptchaVerifier>(client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddScoped<IBotProtection, BotProtectionService>();
        services.AddSingleton(provider => new FailedLogins(
            provider.GetRequiredService<TimeProvider>(),
            configuration.GetValue("AccountLockout:MaxFailedAttempts", 5),
            configuration.GetValue("AccountLockout:Minutes", 3)));
        services.AddHttpContextAccessor();
        services.AddScoped<IHumanVerification, HumanVerification>();

        var perBrowserLimit = configuration.GetValue("RateLimiting:AccountPostsPerBrowserPerMinute", 10);
        var perIpLimit = configuration.GetValue("RateLimiting:AccountPostsPerIpPerMinute", 120);

        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    IsAccountPost(context)
                        ? FixedWindow(BrowserKey(context), perBrowserLimit)
                        : RateLimitPartition.GetNoLimiter("none")),
                PartitionedRateLimiter.Create<HttpContext, string>(context =>
                    IsAccountPost(context)
                        ? FixedWindow("ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"), perIpLimit)
                        : RateLimitPartition.GetNoLimiter("none")));

            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (rejected, _) =>
            {
                rejected.HttpContext.Response.Headers.RetryAfter = "60";
                var page = new RazorComponentResult<TooManyRequests> { StatusCode = StatusCodes.Status429TooManyRequests };
                await page.ExecuteAsync(rejected.HttpContext);
            };
        });

        return services;
    }

    private static bool IsAccountPost(HttpContext context) =>
        HttpMethods.IsPost(context.Request.Method)
        && context.Request.Path.StartsWithSegments("/Account", StringComparison.OrdinalIgnoreCase);

    private static RateLimitPartition<string> FixedWindow(string key, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    private static string BrowserKey(HttpContext context)
    {
        foreach (var cookie in context.Request.Cookies)
        {
            if (cookie.Key.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal) && cookie.Value.Length > 0)
            {
                var hash = SHA256.HashData(Encoding.UTF8.GetBytes(cookie.Value));
                return "br:" + Convert.ToHexString(hash, 0, 12);
            }
        }

        return "br-ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }
}