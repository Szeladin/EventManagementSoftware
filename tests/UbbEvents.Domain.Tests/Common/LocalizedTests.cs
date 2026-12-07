using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Tests.Common;

public class LocalizedTests
{
    [Theory]
    [InlineData("Warsztat", "Workshop", false, "Warsztat")]
    [InlineData("Warsztat", "Workshop", true, "Workshop")]
    [InlineData("Warsztat", null, true, "Warsztat")]
    [InlineData("Warsztat", "", true, "Warsztat")]
    public void PickFallsBackToPolishWhenEnglishIsMissing(string polish, string? english, bool useEnglish, string expected)
    {
        Assert.Equal(expected, Localized.Pick(polish, english, useEnglish));
    }
}