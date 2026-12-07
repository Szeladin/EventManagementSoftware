using System.Globalization;
using System.Resources;
using UbbEvents.Domain.Accounts;
using UbbEvents.Web;

namespace UbbEvents.IntegrationTests.Web;

public sealed class BuiltInRoleNamesTests
{
    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void EveryShownNameIsReserved(string culture)
    {
        var texts = new ResourceManager("UbbEvents.Web.Resources.AdminResource", typeof(AdminResource).Assembly);

        Assert.All(BuiltInRoles.All, role =>
        {
            var shown = texts.GetString($"Role.{role}", CultureInfo.GetCultureInfo(culture))!;
            Assert.True(BuiltInRoles.IsReserved(shown));
            Assert.Equal(shown, BuiltInRoles.DisplayName(role, culture == "en"));
        });
        Assert.Equal("Opiekun", BuiltInRoles.DisplayName("Opiekun", english: false));
    }
}
