using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Programme;
using UbbEvents.Web.Components.Live;

namespace UbbEvents.IntegrationTests.Programme;

public sealed class PlacesFollowerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly PlacesChanges changes = new();
    private readonly FakeTimeProvider time = new();
    private int refreshed;

    private Task RefreshAsync()
    {
        refreshed++;
        return Task.CompletedTask;
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        using var stop = new CancellationTokenSource(Limit);
        while (!done())
        {
            await Task.Delay(10, stop.Token);
        }
    }

    [Fact]
    public async Task ChangesAreGatheredIntoOneRefresh()
    {
        using var closed = new CancellationTokenSource();
        var following = changes.FollowAsync(time, RefreshAsync, closed.Token);
        changes.Notify();
        changes.Notify();
        await Task.Delay(100);
        time.Advance(TimeSpan.FromMilliseconds(PlacesFollower.GatherMilliseconds - 1));
        await Task.Delay(100);
        Assert.Equal(0, refreshed);

        time.Advance(TimeSpan.FromMilliseconds(PlacesFollower.SpreadMilliseconds + 1));
        await UntilAsync(() => refreshed == 1);
        await Task.Delay(100);
        time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(100);
        Assert.Equal(1, refreshed);

        await closed.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => following.WaitAsync(Limit));
    }

    [Fact]
    public async Task ChangeDuringRefreshGivesAnotherOne()
    {
        using var closed = new CancellationTokenSource();
        var following = changes.FollowAsync(time, () =>
        {
            if (++refreshed == 1)
            {
                changes.Notify();
            }

            return Task.CompletedTask;
        }, closed.Token);
        changes.Notify();
        await UntilAsync(() =>
        {
            time.Advance(TimeSpan.FromSeconds(1));
            return refreshed == 2;
        });

        await closed.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => following.WaitAsync(Limit));
    }
}
