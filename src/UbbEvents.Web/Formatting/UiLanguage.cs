using System.Globalization;
using UbbEvents.Domain.Common;

namespace UbbEvents.Web.Formatting;

public static class UiLanguage
{
    public static bool IsEnglish => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";

    public static string Pick(string polish, string? english) => Localized.Pick(polish, english, IsEnglish);
}