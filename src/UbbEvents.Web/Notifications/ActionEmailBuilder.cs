using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Localization;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Web.Components.Emails;

namespace UbbEvents.Web.Notifications;

public sealed class ActionEmailBuilder(
    HtmlRenderer renderer, IStringLocalizer<EmailResource> localizer, IEmailTemplateQueries templates) : IEmailComposer
{
    public async Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
    {
        var kind = EmailKinds.Find(request.Kind)
            ?? throw new ArgumentException($"Nieznany rodzaj wiadomości: {request.Kind}.", nameof(request));
        var recipient = request.Recipient;

        var culture = CultureInfo.GetCultureInfo(recipient.Language == Language.En ? "en" : "pl");
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        var name = string.IsNullOrWhiteSpace(recipient.FirstName) ? null : recipient.FirstName.Trim();
        var values = request.Reservation is { } reservation ? ReservationValues(reservation, culture) : request.Values ?? [];
        var custom = await templates.FindAsync(kind.Code, recipient.Language, ct);
        var subject = custom is null ? localizer[$"{kind.Code}.Subject"].Value : EmailTemplateText.Render(custom.Subject, kind, values);
        var title = custom is null ? localizer[$"{kind.Code}.Title"].Value : EmailTemplateText.Render(custom.Title, kind, values);
        var greeting = name is null ? localizer["Email.GreetingNoName"].Value : localizer["Email.Greeting", name].Value;
        var intro = custom is null ? localizer[$"{kind.Code}.Intro", values].Value : EmailTemplateText.Render(custom.Intro, kind, values);
        var button = request.Url is null ? null : custom?.Button ?? localizer[$"{kind.Code}.Button"].Value;
        var note = custom is null
            ? localizer[kind.SharedNote ? "Email.IgnoreNote" : $"{kind.Code}.Note"].Value
            : custom.Note is null ? null : EmailTemplateText.Render(custom.Note, kind, values);
        var lines = TermLines(request.Terms, culture);
        var signature = localizer["Email.Signature"].Value;
        var footer = localizer["Email.Footer"].Value;

        var parameters = new Dictionary<string, object?>
        {
            [nameof(ActionEmail.Lang)] = culture.TwoLetterISOLanguageName,
            [nameof(ActionEmail.BrandName)] = localizer["Email.Brand"].Value,
            [nameof(ActionEmail.Title)] = title,
            [nameof(ActionEmail.Greeting)] = greeting,
            [nameof(ActionEmail.Intro)] = intro,
            [nameof(ActionEmail.ButtonText)] = button,
            [nameof(ActionEmail.ButtonUrl)] = request.Url,
            [nameof(ActionEmail.Code)] = request.Code,
            [nameof(ActionEmail.LinkFallback)] = localizer["Email.LinkFallback"].Value,
            [nameof(ActionEmail.Note)] = note,
            [nameof(ActionEmail.Signature)] = signature,
            [nameof(ActionEmail.Footer)] = footer,
            [nameof(ActionEmail.Quote)] = request.Quote,
            [nameof(ActionEmail.Lines)] = lines,
        };

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ActionEmail>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        var text = PlainText(title, greeting, intro, ListText(lines), request.Quote, request.Url, request.Code, note, signature, "-- " + footer);

        return new EmailMessage(recipient.Email, FullName(recipient), subject, html, text);
    }

    private IReadOnlyList<string>? TermLines(IReadOnlyList<TermLine>? terms, CultureInfo culture)
    {
        if (terms is null)
        {
            return null;
        }

        if (terms.Count == 0)
        {
            return [localizer["Email.NoTerms"].Value];
        }

        return [.. terms.Select(term =>
    {
        var line = TermText(term, culture);
        return term.IsCancelled ? localizer["Email.TermCancelled", line].Value : line;
    })];
    }

    private static object[] ReservationValues(EmailReservationTerm term, CultureInfo culture)
    {
        var title = culture.TwoLetterISOLanguageName == "en" && !string.IsNullOrWhiteSpace(term.TitleEn) ? term.TitleEn : term.Title;
        var extra = term.Previous is { } previous ? TermText(previous, culture) : term.Detail ?? string.Empty;
        return [title, Day(term.Date, culture), TimeRange(term.StartTime, term.EndTime, culture), term.Place, term.Places, extra];
    }

    private static string TermText(TermLine term, CultureInfo culture) =>
        $"{Day(term.Date, culture)}, {TimeRange(term.StartTime, term.EndTime, culture)}, {term.Place}";

    private static string Day(DateOnly date, CultureInfo culture) => date.ToString("dddd, d MMMM yyyy", culture);

    private static string TimeRange(TimeOnly start, TimeOnly end, CultureInfo culture) =>
        $"{start.ToString("HH:mm", culture)}–{end.ToString("HH:mm", culture)}";

    private static string? ListText(IReadOnlyList<string>? lines) =>
        lines is null ? null : string.Join(Environment.NewLine, lines.Select(line => "- " + line));

    private static string PlainText(params string?[] parts) =>
        string.Join(Environment.NewLine + Environment.NewLine, parts.Where(p => !string.IsNullOrEmpty(p)));

    private static string? FullName(EmailRecipient recipient)
    {
        var full = $"{recipient.FirstName} {recipient.LastName}".Trim();
        return full.Length == 0 ? null : full;
    }
}