using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;

namespace UbbEvents.Application.Tests.Privacy;

public sealed class RunRetentionTests
{
    private static readonly DateTimeOffset Now = new(2030, 5, 20, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeDatabase database = new();
    private readonly FakeRetention retention = new();
    private readonly FakeTimeProvider time = new(Now);

    [Fact]
    public async Task RetentionUsesPeriodsFromSettingsAndCountsAnonymizedEditions()
    {
        database.Settings.Current.Update(10, 3, 24, 30);
        retention.Due = [1, 2, 3];
        retention.AlreadyDone = [2];

        var result = await new RunRetention(retention, database, time, Access.System).ExecuteAsync();

        Assert.Equal((Now.AddMonths(-3), RunRetention.AuditBatchSize), (retention.Before, retention.BatchSize));
        Assert.Equal(new DateOnly(2030, 5, 10), retention.LastDay);
        Assert.Equal([1, 2, 3], retention.Anonymized);
        Assert.Equal(new RetentionResult(5, 2), result);
    }

    private sealed class FakeRetention : IPrivacyRetention
    {
        public IReadOnlyList<int> Due { get; set; } = [];

        public IReadOnlyList<int> AlreadyDone { get; set; } = [];

        public DateTimeOffset? Before { get; private set; }

        public int BatchSize { get; private set; }

        public DateOnly? LastDay { get; private set; }

        public List<int> Anonymized { get; } = [];

        public Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, int batchSize, CancellationToken ct = default)
        {
            (Before, BatchSize) = (before, batchSize);
            return Task.FromResult(5);
        }

        public Task<IReadOnlyList<int>> EditionsEndedByAsync(DateOnly lastDay, CancellationToken ct = default)
        {
            LastDay = lastDay;
            return Task.FromResult(Due);
        }

        public Task<EditionAnonymization?> AnonymizeEditionAsync(int editionId, DateTimeOffset now, CancellationToken ct = default)
        {
            Anonymized.Add(editionId);
            return Task.FromResult(AlreadyDone.Contains(editionId) ? null : new EditionAnonymization(1, 1, 0, 0));
        }
    }
}