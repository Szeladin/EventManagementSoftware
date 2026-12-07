using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.Web;

public sealed class LoginCookieTests
{
    private static CookieBuilder Configured(string environment)
    {
        var cookie = new CookieBuilder { Name = "domyślne", HttpOnly = true };
        LoginCookie.Configure(cookie, new HostingEnvironment { EnvironmentName = environment });
        return cookie;
    }

    [Fact]
    public void OutsideDevelopmentTheCookieBelongsOnlyToThisHost()
    {
        var cookie = Configured(Environments.Production);

        Assert.StartsWith("__Host-", cookie.Name, StringComparison.Ordinal);
        Assert.Equal(("/", null, CookieSecurePolicy.Always, true), (cookie.Path, cookie.Domain, cookie.SecurePolicy, cookie.HttpOnly));
    }

    [Fact]
    public void DevelopmentKeepsTheDefaultName() => Assert.Equal("domyślne", Configured(Environments.Development).Name);
}
