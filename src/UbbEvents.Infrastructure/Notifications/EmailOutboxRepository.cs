using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Notifications;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Notifications;

public sealed class EmailOutboxRepository(AppDbContext db) : IEmailOutbox
{
    public void Enqueue(EmailMessage message, DateTimeOffset now) =>
        db.OutgoingEmails.Add(OutgoingEmail.Create(message.To, message.ToName, message.Subject, message.HtmlBody, message.TextBody, now));

    public async Task<IReadOnlyList<OutgoingEmail>> DueAsync(DateTimeOffset now, int take, CancellationToken ct = default) =>
        await db.OutgoingEmails
            .Where(e => e.Status == EmailStatus.Pending && e.NextAttemptAt <= now)
            .OrderBy(e => e.NextAttemptAt)
            .ThenBy(e => e.Id)
            .Take(take)
            .ToListAsync(ct);

    public void Forget(OutgoingEmail email) => db.Entry(email).State = EntityState.Detached;

    public Task<int> DeleteOldAsync(DateTimeOffset sentBefore, DateTimeOffset failedBefore, CancellationToken ct = default) =>
        db.OutgoingEmails
            .Where(e => (e.Status == EmailStatus.Sent && e.SentAt < sentBefore)
                || (e.Status == EmailStatus.Failed && e.CreatedAt < failedBefore))
            .ExecuteDeleteAsync(ct);
}