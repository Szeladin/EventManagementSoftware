using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Notifications;

public sealed record EmailTemplateContent(string Subject, string Title, string Intro, string? Button, string? Note);

public sealed class EmailTemplate
{
    public const int KindMaxLength = 50;
    public const int SubjectMaxLength = 200;
    public const int TitleMaxLength = 200;
    public const int IntroMaxLength = 2000;
    public const int ButtonMaxLength = 60;
    public const int NoteMaxLength = 1000;

    private EmailTemplate()
    {
    }

    public int Id { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public Language Language { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Intro { get; private set; } = string.Empty;
    public string? Button { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public string? UpdatedById { get; private set; }

    public EmailTemplateContent Content => new(Subject, Title, Intro, Button, Note);

    public static EmailTemplate Create(
        EmailKind kind, Language language, EmailTemplateContent content, string userId, DateTimeOffset now)
    {
        var template = new EmailTemplate { Kind = kind.Code, Language = language };
        template.Update(kind, content, userId, now);
        return template;
    }

    public void Update(EmailKind kind, EmailTemplateContent content, string userId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (kind.Code != Kind)
        {
            throw new ArgumentException("Szablon należy do innego rodzaju wiadomości.", nameof(kind));
        }

        var subject = Text.Required(content.Subject, SubjectMaxLength);
        var title = Text.Required(content.Title, TitleMaxLength);
        var intro = Text.Required(content.Intro, IntroMaxLength);
        var button = kind.HasButton ? Text.Required(content.Button, ButtonMaxLength) : null;
        var note = Text.Optional(content.Note, NoteMaxLength);

        var unknown = new[] { subject, title, intro, note }.Any(text => EmailTemplateText.UnknownFields(text, kind).Count > 0)
            || EmailTemplateText.UnknownFields(button, kind with { Fields = [] }).Count > 0;
        if (unknown)
        {
            throw new DomainException(DomainErrors.UnknownTemplateField);
        }

        Subject = subject.ReplaceLineEndings(" ");
        Title = title.ReplaceLineEndings(" ");
        Intro = intro;
        Button = button;
        Note = note;
        UpdatedAt = now;
        UpdatedById = userId;
    }
}