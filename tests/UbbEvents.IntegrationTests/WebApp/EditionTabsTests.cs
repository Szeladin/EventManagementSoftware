using UbbEvents.Web.Components.Pages.Admin.Editions;

namespace UbbEvents.IntegrationTests.WebApp;

public sealed class EditionTabsTests
{
    [Theory]
    [InlineData(null, EditionTab.Details)]
    [InlineData("details", EditionTab.Details)]
    [InlineData("windows", EditionTab.Windows)]
    [InlineData("nieznana", EditionTab.Details)]
    public void UnknownTabOpensDetails(string? slug, EditionTab expected) => Assert.Equal(expected, EditionTabs.Find(slug));
}
