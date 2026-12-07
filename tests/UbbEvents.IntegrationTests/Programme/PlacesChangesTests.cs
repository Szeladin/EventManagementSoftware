using UbbEvents.Infrastructure.Programme;

namespace UbbEvents.IntegrationTests.Programme;

public sealed class PlacesChangesTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly PlacesChanges changes = new();

    [Fact]
    public async Task WaitingEndsWithTheNextChange()
    {
        var waiting = changes.WaitAsync(changes.Version);
        Assert.False(waiting.IsCompleted);

        changes.Notify();

        Assert.Equal(1, await waiting.WaitAsync(Limit));
        Assert.False(changes.WaitAsync(1).IsCompleted);
    }

    [Fact]
    public async Task ChangeFromBeforeWaitingIsNotMissed()
    {
        changes.Notify();
        changes.Notify();

        Assert.Equal(2, await changes.WaitAsync(0).WaitAsync(Limit));
    }

    [Fact]
    public async Task EveryoneIsTold()
    {
        var waiting = Enumerable.Range(0, 50).Select(_ => changes.WaitAsync(0)).ToList();

        changes.Notify();

        Assert.All(await Task.WhenAll(waiting).WaitAsync(Limit), version => Assert.Equal(1, version));
    }

    [Fact]
    public async Task WaitingCanBeAbandoned()
    {
        using var stop = new CancellationTokenSource();
        var waiting = changes.WaitAsync(0, stop.Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(Limit));
    }
}
