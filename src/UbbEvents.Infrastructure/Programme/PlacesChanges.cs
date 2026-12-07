using UbbEvents.Application.Programme;

namespace UbbEvents.Infrastructure.Programme;

public sealed class PlacesChanges : IPlacesChanges
{
    private readonly Lock sync = new();
    private TaskCompletionSource next = NewSignal();
    private long version;

    public long Version => Interlocked.Read(ref version);

    public void Notify()
    {
        TaskCompletionSource reached;
        lock (sync)
        {
            version++;
            reached = next;
            next = NewSignal();
        }

        reached.TrySetResult();
    }

    public async Task<long> WaitAsync(long seen, CancellationToken ct = default)
    {
        Task signal;
        lock (sync)
        {
            if (version != seen)
            {
                return version;
            }

            signal = next.Task;
        }

        await signal.WaitAsync(ct);
        return Version;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
