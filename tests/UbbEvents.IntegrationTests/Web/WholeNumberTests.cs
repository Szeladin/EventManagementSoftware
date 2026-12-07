using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Localization;
using UbbEvents.Web;
using UbbEvents.Web.Components.Inputs;

namespace UbbEvents.IntegrationTests.Web;

public sealed class WholeNumberTests
{
    private const string Message = "Wpisz liczbę całkowitą.";

    private sealed class Texts : IStringLocalizer<SharedResource>
    {
        public LocalizedString this[string name] => new(name, name == "Form.WholeNumber" ? Message : name);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static (bool Parsed, object? Value, string? Error) Parse(string text)
    {
        var field = new WholeNumber<int?>();
        typeof(WholeNumber<int?>).GetProperty("Texts", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(field, new Texts());
        object?[] arguments = [text, null, null];
        var parsed = (bool)typeof(WholeNumber<int?>)
            .GetMethod("TryParseValueFromString", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(field, arguments)!;
        return (parsed, arguments[1], (string?)arguments[2]);
    }

    private static string Web([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "..", "src", "UbbEvents.Web"));

    [Fact]
    public void FractionAndTextGetTheMessageWithoutFieldName()
    {
        Assert.Equal<(bool, object?, string?)>((false, null, Message), Parse("10.5"));
        Assert.Equal<(bool, object?, string?)>((false, null, Message), Parse("abc"));
        Assert.Equal<(bool, object?, string?)>((true, 12, null), Parse("12"));
    }

    [Fact]
    public void EveryNumberFieldUsesItInBothLanguages()
    {
        var pages = Directory.EnumerateFiles(Path.Combine(Web(), "Components"), "*.razor", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .ToList();

        Assert.DoesNotContain(pages, page => page.Contains("<InputNumber", StringComparison.Ordinal));
        Assert.True(pages.Sum(page => page.Split("<WholeNumber").Length - 1) >= 19);
        foreach (var language in new[] { "SharedResource.resx", "SharedResource.en.resx" })
        {
            Assert.Contains("name=\"Form.WholeNumber\"", File.ReadAllText(Path.Combine(Web(), "Resources", language)), StringComparison.Ordinal);
        }
    }
}
