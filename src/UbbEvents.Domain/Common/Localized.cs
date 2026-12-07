namespace UbbEvents.Domain.Common;

public static class Localized
{
    public static string Pick(string polish, string? english, bool useEnglish) =>
        useEnglish && !string.IsNullOrEmpty(english) ? english : polish;
}