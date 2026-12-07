using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using System.Globalization;
using UbbEvents.Web;
using UbbEvents.Web.Identity;

namespace UbbEvents.IntegrationTests.Web;

public sealed class IdentityErrorTests
{
    private static LocalizedIdentityErrorDescriber Describer(string culture)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        return new LocalizedIdentityErrorDescriber(
            services.BuildServiceProvider().GetRequiredService<IStringLocalizer<AccountResource>>());
    }

    [Fact]
    public void MessagesFollowPageLanguage()
    {
        Assert.Equal("Hasło musi mieć co najmniej 10 znaków.", Describer("pl").PasswordTooShort(10).Description);
        Assert.Equal("Password must be at least 10 characters.", Describer("en").PasswordTooShort(10).Description);
    }

    [Fact]
    public void TakenUserNameIsReportedAsTakenEmail()
    {
        var describer = Describer("pl");

        Assert.Equal("DuplicateEmail", describer.DuplicateUserName("anna@test.local").Code);
        Assert.Equal(describer.DuplicateEmail("anna@test.local").Description, describer.DuplicateUserName("anna@test.local").Description);
    }
}