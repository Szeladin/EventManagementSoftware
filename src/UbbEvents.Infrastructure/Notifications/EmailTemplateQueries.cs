using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Notifications;

public sealed class EmailTemplateQueries(IDbContextFactory<AppDbContext> factory) : IEmailTemplateQueries
{
    public async Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.EmailTemplates.AsNoTracking()
            .OrderBy(t => t.Kind).ThenBy(t => t.Language)
            .Select(t => new EmailTemplateRow(t.Kind, t.Language, t.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<EmailTemplateContent?> FindAsync(string kind, Language language, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.EmailTemplates.AsNoTracking()
            .Where(t => t.Kind == kind && t.Language == language)
            .Select(t => new EmailTemplateContent(t.Subject, t.Title, t.Intro, t.Button, t.Note))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<EmailTemplateItem?> GetAsync(string kind, Language language, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.EmailTemplates.FirstOrDefaultAsync(t => t.Kind == kind && t.Language == language, ct) is { } template
            ? new EmailTemplateItem(template.Content, db.RowVersionOf(template))
            : null;
    }
}