using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace UbbEvents.IntegrationTests.Architecture;

public sealed partial class TextFieldTests
{
    private static readonly string[] Exempt =
    [
        "Input.Email", "Input.NewEmail", "Input.Code", "Input.TwoFactorCode", "Input.RecoveryCode",
    ];

    [GeneratedRegex(@"<(InputText|InputTextArea|textarea|input)\b(?:""[^""]*(?:\[""[^""]*""\][^""]*)?""|[^"">])*>")]
    private static partial Regex Field();

    [GeneratedRegex(@"type=""(?!text""|email"")[^""]*""|\bdisabled\s|\bname=""@BotProtection")]
    private static partial Regex NotText();

    [GeneratedRegex(@"\bid=""([^""]*)""")]
    private static partial Regex Id();

    private static string Components([CallerFilePath] string file = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "..", "src", "UbbEvents.Web", "Components"));

    [Fact]
    public void TextFieldsHaveMaximumLength()
    {
        var fields = Directory.EnumerateFiles(Components(), "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => Field().Matches(File.ReadAllText(file)).Select(match => (File: Path.GetFileName(file), Html: match.Value)))
            .Where(field => !NotText().IsMatch(field.Html) && !Exempt.Contains(Id().Match(field.Html).Groups[1].Value))
            .ToList();

        Assert.True(fields.Count > 40);
        Assert.DoesNotContain(fields, field => !field.Html.Contains("maxlength=", StringComparison.Ordinal));
    }
}
