using System.Security.Cryptography;

namespace UbbEvents.Web.Security;

public static class SecurityHeaders
{
    private const string NonceKey = "csp-nonce";

    public static string Nonce(HttpContext context) => context.Items[NonceKey] as string ?? string.Empty;

    public static WebApplication UseSecurityHeaders(this WebApplication app)
    {
        var development = app.Environment.IsDevelopment();
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XFrameOptions = "SAMEORIGIN";
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";

            if (context.Items[NonceKey] is not string)
            {
                context.Items[NonceKey] = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers.ContentSecurityPolicy = Policy(Nonce(context), development);
                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
        return app;
    }

    private static string Policy(string nonce, bool development) =>
        "default-src 'self'; "
        + $"script-src 'self' 'nonce-{nonce}' https://www.google.com/recaptcha/ https://www.gstatic.com/recaptcha/; "
        + "style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; "
        + (development ? "connect-src 'self' ws://localhost:* wss://localhost:*; " : "connect-src 'self'; ")
        + "frame-src https://www.google.com/recaptcha/ https://recaptcha.google.com/recaptcha/; "
        + "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";
}
