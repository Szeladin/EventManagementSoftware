using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Configuration;

namespace UbbEvents.Application.Privacy;

public sealed record RetentionResult(int AuditEntriesDeleted, int EditionsAnonymized);

public sealed record EditionAnonymization(int Reservations, int Leaders, int Proposals, int WaitlistEntries);

public interface IPrivacyRetention
{
    Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, int batchSize, CancellationToken ct = default);

    Task<IReadOnlyList<int>> EditionsEndedByAsync(DateOnly lastDay, CancellationToken ct = default);

    Task<EditionAnonymization?> AnonymizeEditionAsync(int editionId, DateTimeOffset now, CancellationToken ct = default);
}

[InternalOnly]
public sealed class RunRetention(IPrivacyRetention retention, IUnitOfWorkFactory units, TimeProvider time, AccessGuard guard)
{
    public const int AuditBatchSize = 1000;

    public async Task<RetentionResult> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<RunRetention>(ct);

        AppSettings settings;
        await using (var work = await units.BeginAsync(ct))
        {
            settings = await work.Settings.GetAsync(ct);
        }

        var now = time.GetUtcNow();
        var deleted = await retention.DeleteAuditEntriesAsync(settings.AuditEntriesKeptSince(now), AuditBatchSize, ct);

        var anonymized = 0;
        foreach (var editionId in await retention.EditionsEndedByAsync(settings.LastDayToAnonymize(time.Today()), ct))
        {
            if (await retention.AnonymizeEditionAsync(editionId, now, ct) is not null)
            {
                anonymized++;
            }
        }

        return new RetentionResult(deleted, anonymized);
    }
}