using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Offers;
using UbbEvents.Web.Components.Live;

namespace UbbEvents.IntegrationTests.Offers;

public sealed class CommentsFollowerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly CommentSignals signals = new();
    private readonly FakeTimeProvider time = new();
    private int refreshed;

    private async Task UntilAsync(int expected)
    {
        using var stop = new CancellationTokenSource(Limit);
        while (refreshed < expected)
        {
            time.Advance(TimeSpan.FromMilliseconds(CommentsFollower.GatherMilliseconds));
            await Task.Delay(10, stop.Token);
        }
    }

    private async Task QuietAsync()
    {
        for (var i = 0; i < 10; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10);
        }
    }

    [Fact]
    public async Task OnlyCommentsOfTheFollowedOfferRefresh()
    {
        using var closed = new CancellationTokenSource();
        var following = signals.FollowAsync(7, time, () => { refreshed++; return Task.CompletedTask; }, closed.Token);

        signals.Notify(8);
        await QuietAsync();
        Assert.Equal(0, refreshed);

        signals.Notify(7);
        signals.Notify(7);
        await UntilAsync(1);
        await QuietAsync();
        Assert.Equal(1, refreshed);

        signals.Notify(7);
        await UntilAsync(2);
        await closed.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => following.WaitAsync(Limit));
        Assert.Equal(0, signals.Followed);
        signals.Notify(7);
        Assert.Equal(2, refreshed);
    }

    [Fact]
    public async Task CommentDuringRefreshGivesAnotherOne()
    {
        using var closed = new CancellationTokenSource();
        var following = signals.FollowAsync(
            7,
            time,
            () =>
            {
                if (++refreshed == 1)
                {
                    signals.Notify(7);
                }

                return Task.CompletedTask;
            },
            closed.Token);

        signals.Notify(7);
        await UntilAsync(2);

        await closed.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => following.WaitAsync(Limit));
    }

    [Fact]
    public void EachFollowerIsToldAndLeavesOnlyItself()
    {
        var told = new List<string>();
        var first = signals.Subscribe(7, () => told.Add("a"));
        using var second = signals.Subscribe(7, () => told.Add("b"));

        signals.Notify(7);
        first.Dispose();
        first.Dispose();
        signals.Notify(7);

        Assert.Equal(["a", "b", "b"], told);
        Assert.Equal(1, signals.Followed);
    }
}
