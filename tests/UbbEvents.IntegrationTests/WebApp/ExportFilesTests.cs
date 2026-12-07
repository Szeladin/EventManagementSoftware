using UbbEvents.Web.Exports;

namespace UbbEvents.IntegrationTests.WebApp;

public sealed class ExportFilesTests
{
    private static readonly DateOnly Day = new(2030, 5, 20);

    [Theory]
    [InlineData("Festiwal Nauki 2030", "oferty_festiwal-nauki-2030_2030-05-20.xlsx")]
    [InlineData("Żółta łódź / Świat", "oferty_zolta-lodz-swiat_2030-05-20.xlsx")]
    [InlineData(null, "oferty_wszystkie_2030-05-20.xlsx")]
    [InlineData("  ", "oferty_wszystkie_2030-05-20.xlsx")]
    [InlineData("Наука", "oferty_wszystkie_2030-05-20.xlsx")]
    public void NameHasKindScopeAndDay(string? scope, string expected) =>
        Assert.Equal(expected, ExportFiles.Name("Oferty", scope, "wszystkie", Day));
}
