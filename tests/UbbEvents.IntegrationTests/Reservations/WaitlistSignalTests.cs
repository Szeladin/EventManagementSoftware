using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Reservations;

namespace UbbEvents.IntegrationTests.Reservations;

public sealed class WaitlistSignalTests
{
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task SignalWakesTheWorkerBeforeTheInterval()
    {
        using var signal = new WaitlistSignal();
        var time = new FakeTimeProvider();

        var waiting = signal.WaitAsync(Minute, time, CancellationToken.None);
        Assert.False(waiting.IsCompleted);
        signal.PlacesFreed();

        Assert.True(await waiting.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task WithoutSignalTheWorkerWakesAfterTheInterval()
    {
        using var signal = new WaitlistSignal();
        var time = new FakeTimeProvider();

        var waiting = signal.WaitAsync(Minute, time, CancellationToken.None);
        time.Advance(Minute);

        Assert.False(await waiting.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task ManySignalsBeforeWakingGiveOneRun()
    {
        using var signal = new WaitlistSignal();
        var time = new FakeTimeProvider();
        signal.PlacesFreed();
        signal.PlacesFreed();

        Assert.True(await signal.WaitAsync(Minute, time, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));
        var second = signal.WaitAsync(Minute, time, CancellationToken.None);
        Assert.False(second.IsCompleted);
        time.Advance(Minute);
        Assert.False(await second.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}