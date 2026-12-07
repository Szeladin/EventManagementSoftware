using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Notifications;

public sealed record EmailTemplateRow(string Kind, Language Language, DateTimeOffset UpdatedAt);

public sealed record EmailTemplateInput(string Kind, Language Language, EmailTemplateContent Content, string? RowVersion = null);

public sealed record EmailTemplateItem(EmailTemplateContent Content, string RowVersion);

public interface IEmailTemplateQueries
{
    Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct = default);

    Task<EmailTemplateContent?> FindAsync(string kind, Language language, CancellationToken ct = default);

    Task<EmailTemplateItem?> GetAsync(string kind, Language language, CancellationToken ct = default);
}

public interface IEmailTemplateRepository
{
    Task<EmailTemplate?> FindAsync(string kind, Language language, CancellationToken ct = default);

    bool TrySetVersion(EmailTemplate emailTemplate, string? rowVersion);

    void Add(EmailTemplate emailTemplate);

    void Remove(EmailTemplate emailTemplate);
}