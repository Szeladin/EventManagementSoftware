using System.Globalization;
using System.Text.RegularExpressions;

namespace UbbEvents.Domain.Notifications;

public static partial class EmailTemplateText
{
    public static string Render(string text, EmailKind kind, IReadOnlyList<object?> values) =>
        NamedField().Replace(text, match =>
        {
            var field = kind.Fields.FirstOrDefault(f => f.Matches(match.Groups[1].Value));
            return field is not null && field.Index < values.Count
                ? Convert.ToString(values[field.Index], CultureInfo.CurrentCulture) ?? string.Empty
                : match.Value;
        });

    public static IReadOnlyList<string> UnknownFields(string? text, EmailKind kind) =>
        text is null
            ? []
            : [.. NamedField().Matches(text)
                .Where(m => !kind.Fields.Any(f => f.Matches(m.Groups[1].Value)))
                .Select(m => m.Value)
                .Distinct()];

    public static string FromPositional(string text, EmailKind kind, bool english) =>
        NumberedField().Replace(text, match =>
        {
            var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            return kind.Fields.FirstOrDefault(f => f.Index == index)?.Token(english) ?? match.Value;
        });

    [GeneratedRegex(@"\{(\p{L}[\p{L}\p{Nd}]*)\}")]
    private static partial Regex NamedField();

    [GeneratedRegex(@"\{(\d)\}")]
    private static partial Regex NumberedField();
}