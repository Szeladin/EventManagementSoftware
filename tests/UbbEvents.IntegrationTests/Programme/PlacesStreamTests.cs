using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Programme;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.IntegrationTests.Programme;

public sealed class PlacesStreamTests : IDisposable
{
    private readonly PlacesChanges changes = new();
    private readonly FakeTimeProvider time = new();
    private readonly FakeLifetime lifetime = new();

    public void Dispose() => lifetime.Dispose();

    private PlacesStream Stream(int all = 10, int perAddress = 10) => new(changes, time, lifetime, all, perAddress);

    [Fact]
    public async Task SeveralChangesGiveOneEventAfterTwoSeconds()
    {
        using var closed = new CancellationTokenSource();
        await using var items = Stream().ReadAsync(closed.Token).GetAsyncEnumerator();
        Assert.True(await items.MoveNextAsync());
        Assert.Equal(PlacesStream.AliveName, items.Current.EventType);

        var next = items.MoveNextAsync().AsTask();
        changes.Notify();
        await AdvanceUntilAsync(next, TimeSpan.FromMilliseconds(500), 3, changes.Notify);

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(PlacesStream.EventName, items.Current.EventType);
        Assert.Equal(changes.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), items.Current.Data);
        var quiet = items.MoveNextAsync().AsTask();
        await Task.Delay(50);
        Assert.False(quiet.IsCompleted);
        await closed.CancelAsync();
        Assert.False(await quiet.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    private async Task AdvanceUntilAsync(Task task, TimeSpan step, int quiet, Action between)
    {
        for (var i = 0; i < 40 && !task.IsCompleted; i++)
        {
            await Task.Delay(20);
            if (i < quiet)
            {
                Assert.False(task.IsCompleted);
                between();
            }

            time.Advance(step);
        }
    }

    [Fact]
    public async Task QuietConnectionIsKeptAliveEveryTwentyFiveSeconds()
    {
        await using var items = Stream().ReadAsync().GetAsyncEnumerator();
        await items.MoveNextAsync();

        var next = items.MoveNextAsync().AsTask();
        time.Advance(TimeSpan.FromSeconds(24));
        await Task.Delay(50);
        Assert.False(next.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));

        Assert.True(await next.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(PlacesStream.AliveName, items.Current.EventType);
    }

    [Fact]
    public async Task ClosedPageAndStoppingApplicationEndTheStream()
    {
        using var closed = new CancellationTokenSource();
        await using var first = Stream().ReadAsync(closed.Token).GetAsyncEnumerator();
        await using var second = Stream().ReadAsync().GetAsyncEnumerator();
        await first.MoveNextAsync();
        await second.MoveNextAsync();
        var firstNext = first.MoveNextAsync().AsTask();
        var secondNext = second.MoveNextAsync().AsTask();

        await closed.CancelAsync();
        Assert.False(await firstNext.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(secondNext.IsCompleted);

        lifetime.StopApplication();
        Assert.False(await secondNext.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void ConnectionsAreLimitedPerAddressAndTogether()
    {
        var stream = Stream(all: 3, perAddress: 2);

        Assert.True(stream.TryEnter("10.0.0.1"));
        Assert.True(stream.TryEnter("10.0.0.1"));
        Assert.False(stream.TryEnter("10.0.0.1"));
        Assert.Equal(2, stream.Connections);
        Assert.True(stream.TryEnter("10.0.0.2"));
        Assert.False(stream.TryEnter("10.0.0.3"));

        stream.Leave("10.0.0.1");
        Assert.True(stream.TryEnter("10.0.0.1"));
        Assert.Equal(3, stream.Connections);
    }

    private sealed class FakeLifetime : IHostApplicationLifetime, IDisposable
    {
        private readonly CancellationTokenSource stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => stopping.Cancel();

        public void Dispose() => stopping.Dispose();
    }
}
