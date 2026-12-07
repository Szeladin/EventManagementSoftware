using System.Collections.Concurrent;
using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using UbbEvents.Application.Programme;

namespace UbbEvents.Web.Components.Pages.Programme;

public sealed class PlacesStream(
    IPlacesChanges changes, TimeProvider time, IHostApplicationLifetime lifetime, int maxConnections = 2000, int maxPerAddress = 400)
{
    public const string Path = "/program/na-zywo";
    public const string EventName = "places";
    public const string AliveName = "alive";
    private static readonly TimeSpan Gather = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Alive = TimeSpan.FromSeconds(25);
    private readonly ConcurrentDictionary<string, int> perAddress = new();
    private int connections;

    public int Connections => Volatile.Read(ref connections);

    public bool TryEnter(string address)
    {
        if (Interlocked.Increment(ref connections) > maxConnections)
        {
            Interlocked.Decrement(ref connections);
            return false;
        }

        if (perAddress.AddOrUpdate(address, 1, (_, count) => count + 1) > maxPerAddress)
        {
            Leave(address);
            return false;
        }

        return true;
    }

    public void Leave(string address)
    {
        Interlocked.Decrement(ref connections);
        if (perAddress.AddOrUpdate(address, 0, (_, count) => count - 1) <= 0)
        {
            perAddress.TryRemove(new KeyValuePair<string, int>(address, 0));
        }
    }

    public async IAsyncEnumerable<SseItem<string>> ReadAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.ApplicationStopping);
        var seen = changes.Version;
        yield return new SseItem<string>("", AliveName);
        while (!stop.IsCancellationRequested)
        {
            var current = await NextAsync(seen, stop.Token);
            if (current is null)
            {
                yield break;
            }

            yield return current == seen
                ? new SseItem<string>("", AliveName)
                : new SseItem<string>(current.Value.ToString(CultureInfo.InvariantCulture), EventName);
            seen = current.Value;
        }
    }

    private async Task<long?> NextAsync(long seen, CancellationToken ct)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var changed = changes.WaitAsync(seen, wait.Token);
        try
        {
            if (await Task.WhenAny(changed, Task.Delay(Alive, time, wait.Token)) != changed)
            {
                await wait.CancelAsync();
                return ct.IsCancellationRequested ? null : seen;
            }

            await changed;
            await Task.Delay(Gather, time, ct);
            await wait.CancelAsync();
            return changes.Version;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}
