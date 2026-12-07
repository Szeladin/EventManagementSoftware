using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Web.Notifications;

namespace UbbEvents.IntegrationTests.Web;

public sealed class AppLinksTests
{
    private static string Link(string? publicUrl, string path, params string[] listening) =>
        EmailServices.Create(publicUrl, listening).BuildServiceProvider().GetRequiredService<AppLinks>().To(path);

    [Fact]
    public void PublicUrlKeepsItsPath()
    {
        Assert.Equal(
            "https://ubb.edu.pl/wydarzenia/Account/Login?x=1",
            Link("https://ubb.edu.pl/wydarzenia", "/Account/Login?x=1", "http://localhost:5124"));
    }

    [Fact]
    public void WithoutPublicUrlHttpsListeningAddressIsUsed()
    {
        Assert.Equal(
            "https://localhost:7018/Account/Login",
            Link(null, "Account/Login", "http://+:5124", "https://+:7018"));
    }
}