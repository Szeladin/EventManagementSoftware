using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Notifications;

public sealed class EmailTemplateRepository(AppDbContext db) : IEmailTemplateRepository
{
    public Task<EmailTemplate?> FindAsync(string kind, Language language, CancellationToken ct = default) =>
        db.EmailTemplates.FirstOrDefaultAsync(t => t.Kind == kind && t.Language == language, ct);

    public bool TrySetVersion(EmailTemplate emailTemplate, string? rowVersion) => db.TrySetRowVersion(emailTemplate, rowVersion);

    public void Add(EmailTemplate emailTemplate) => db.EmailTemplates.Add(emailTemplate);

    public void Remove(EmailTemplate emailTemplate) => db.EmailTemplates.Remove(emailTemplate);
}