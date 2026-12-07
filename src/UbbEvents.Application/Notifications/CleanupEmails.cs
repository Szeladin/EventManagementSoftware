using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Notifications;

[InternalOnly]
public sealed class CleanupEmails(IUnitOfWorkFactory units, TimeProvider time, AccessGuard guard)
{
    public async Task<int> ExecuteAsync(int keepSentDays, int keepFailedDays, CancellationToken ct = default)
    {
        await guard.EnsureAsync<CleanupEmails>(ct);

        await using var work = await units.BeginAsync(ct);
        var now = time.GetUtcNow();
        return await work.Emails.DeleteOldAsync(now.AddDays(-keepSentDays), now.AddDays(-keepFailedDays), ct);
    }
}
