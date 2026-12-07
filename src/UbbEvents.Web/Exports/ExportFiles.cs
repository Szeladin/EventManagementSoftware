using System.Globalization;
using System.Text;
using UbbEvents.Application.Exports;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Exports;

public static class ExportFiles
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static string Name(string kind, string? scope, string all, DateOnly day)
    {
        var part = Slug(scope ?? "");
        return $"{Slug(kind)}_{(part.Length == 0 ? Slug(all) : part)}_{DateText.Iso(day)}.xlsx";
    }

    public static string Slug(string text)
    {
        var plain = new StringBuilder();
        foreach (var c in text.Replace('ł', 'l').Replace('Ł', 'L').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            plain.Append(char.IsAsciiLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        var slug = string.Join('-', plain.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        return slug[..Math.Min(slug.Length, 60)].TrimEnd('-');
    }

    public static IResult File(IWorkbookWriter writer, Workbook workbook, string name, HttpContext http)
    {
        using var stream = new MemoryStream();
        writer.Write(workbook, stream);
        http.Response.Headers.CacheControl = "no-store";
        return Results.File(stream.ToArray(), ContentType, name);
    }
}