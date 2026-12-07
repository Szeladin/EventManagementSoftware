using UbbEvents.Application.Reservations;

namespace UbbEvents.Infrastructure.Reservations;

public sealed class WaitlistSignal : IWaitlistSignal, IDisposable
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void PlacesFreed()
    {
        try
        {
            signal.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    public async Task<bool> WaitAsync(TimeSpan timeout, TimeProvider time, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var signalled = signal.WaitAsync(stop.Token);
        var finished = await Task.WhenAny(signalled, Task.Delay(timeout, time, stop.Token));
        await stop.CancelAsync();
        return finished == signalled && signalled.IsCompletedSuccessfully;
    }

    public void Dispose() => signal.Dispose();
}