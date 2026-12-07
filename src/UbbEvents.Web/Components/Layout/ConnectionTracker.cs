using Microsoft.AspNetCore.Components.Server.Circuits;

namespace UbbEvents.Web.Components.Layout;

public sealed class ConnectionTracker : CircuitHandler
{
    private readonly Lock sync = new();
    private bool connected = true;
    private Func<Task>? waiting;

    public Task WhenConnectedAsync(Func<Task> action)
    {
        lock (sync)
        {
            if (!connected)
            {
                waiting = action;
                return Task.CompletedTask;
            }
        }

        return action();
    }

    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            connected = false;
        }

        return Task.CompletedTask;
    }

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Func<Task>? action;
        lock (sync)
        {
            connected = true;
            action = waiting;
            waiting = null;
        }

        return action?.Invoke() ?? Task.CompletedTask;
    }
}
