namespace UbbEvents.Web.Security;

public static class LoginCookie
{
    public const string ProductionName = "__Host-UbbEvents.Login";

    public static void Configure(CookieBuilder cookie, IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            return;
        }

        cookie.Name = ProductionName;
        cookie.Path = "/";
        cookie.SecurePolicy = CookieSecurePolicy.Always;
    }
}
