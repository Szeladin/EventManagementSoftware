using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Web.Notifications;

namespace UbbEvents.IntegrationTests.Web;

public sealed class AccountLinksTests
{
    private static IAccountLinks Links()
    {
        var services = EmailServices.Create("https://wydarzenia.test", "http://0.0.0.0:5000");
        services.AddScoped<IAccountLinks, AccountLinks>();
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IAccountLinks>();
    }

    [Fact]
    public void ConfirmationLinkHasPublicAddressAndEncodedToken()
    {
        var link = Links().ConfirmEmail("u1", "a+b/c=", "/oferty");

        Assert.Equal("https://wydarzenia.test/Account/ConfirmEmail?userId=u1&code=YStiL2M9&returnUrl=%2Foferty", link);
    }

    [Fact]
    public void EmailChangeLinkCarriesNewAddress()
    {
        var link = Links().ConfirmEmailChange("u1", "nowy@test.local", "t");

        Assert.Equal("https://wydarzenia.test/Account/ConfirmEmailChange?userId=u1&email=nowy@test.local&code=dA", link);
    }

    [Fact]
    public void ResetLinkWithoutReturnAddress()
    {
        Assert.Equal("https://wydarzenia.test/Account/ResetPassword?userId=u1&code=dA", Links().ResetPassword("u1", "t"));
        Assert.Equal("https://wydarzenia.test/Account/ForgotPassword", Links().ForgotPassword());
    }

    [Fact]
    public void SignInLinkLeadsToLoginPage()
    {
        Assert.Equal("https://wydarzenia.test/Account/Login", Links().SignIn());
        Assert.Equal("https://wydarzenia.test/admin", Links().Panel());
    }
}