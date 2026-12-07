using System.Globalization;
using Microsoft.Extensions.Localization;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Web.Components.Pages.Admin.Emails;

public sealed class EmailTemplateForm
{
    public string Subject { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Intro { get; set; } = string.Empty;
    public string? Button { get; set; }
    public string? Note { get; set; }

    public static EmailTemplateForm From(EmailTemplateContent content) => new()
    {
        Subject = content.Subject,
        Title = content.Title,
        Intro = content.Intro,
        Button = content.Button,
        Note = content.Note,
    };

    public EmailTemplateContent ToContent(EmailKind kind) =>
        new(Subject, Title, Intro, kind.HasButton ? Button : null, string.IsNullOrWhiteSpace(Note) ? null : Note);

    public IReadOnlyList<string> UnknownFields(EmailKind kind) =>
        [.. new[] { Subject, Title, Intro, Note }.SelectMany(text => EmailTemplateText.UnknownFields(text, kind))
            .Concat(EmailTemplateText.UnknownFields(Button, kind with { Fields = [] }))
            .Distinct()];

    public static EmailTemplateForm Default(EmailKind kind, Language language, IStringLocalizer<EmailResource> texts)
    {
        var english = language == Language.En;
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(english ? "en" : "pl");
        try
        {
            string Text(string key) => EmailTemplateText.FromPositional(texts[key].Value, kind, english);
            return new EmailTemplateForm
            {
                Subject = Text($"{kind.Code}.Subject"),
                Title = Text($"{kind.Code}.Title"),
                Intro = Text($"{kind.Code}.Intro"),
                Button = kind.HasButton ? texts[$"{kind.Code}.Button"].Value : null,
                Note = Text(kind.SharedNote ? "Email.IgnoreNote" : $"{kind.Code}.Note"),
            };
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    public static object?[] SampleValues(EmailKind kind, Language language)
    {
        var english = language == Language.En;
        var culture = CultureInfo.GetCultureInfo(english ? "en" : "pl");
        var values = new object?[kind.Fields.Count == 0 ? 0 : kind.Fields.Max(f => f.Index) + 1];
        foreach (var field in kind.Fields)
        {
            values[field.Index] = field.Key switch
            {
                "Title" => english ? "3D printing from design to model" : "Drukowanie 3D od projektu do modelu",
                "Edition" => english ? "Science Festival 2026" : "Festiwal Nauki 2026",
                "Date" => new DateOnly(2026, 12, 12).ToString("dddd, d MMMM yyyy", culture),
                "Time" => "10:00–11:30",
                "Place" => english ? "Building A, room A016" : "Budynek A, sala A016",
                "Seats" => 2,
                "PreviousTerm" => new DateOnly(2026, 12, 11).ToString("dddd, d MMMM yyyy", culture) + ", 09:00–10:30",
                "Activity" => english ? "Drone show" : "Pokaz dronów",
                "Roles" => english ? "Coordinator" : "Koordynator",
                "DeletionDate" => new DateOnly(2027, 1, 31).ToString("d MMMM yyyy", culture),
                _ => field.Token(english),
            };
        }

        return values;
    }
}