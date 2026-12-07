using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using UbbEvents.Application.Security;
using UbbEvents.Infrastructure.Security;
using UbbEvents.Web.Security;

namespace UbbEvents.Web.Components.Live;

public abstract class LiveWatch : ComponentBase, IDisposable
{
    private readonly CancellationTokenSource closed = new();

    [CascadingParameter]
    private Task<AuthenticationState> AuthState { get; set; } = default!;

    [Inject]
    private ILoggerFactory Loggers { get; set; } = default!;

    [Inject]
    protected TimeProvider Time { get; set; } = default!;

    [Parameter, EditorRequired]
    public EventCallback OnChange { get; set; }

    protected abstract Task FollowAsync(Func<Task> refresh, CancellationToken ct);

    protected override void OnAfterRender(bool firstRender)
    {
        if (firstRender)
        {
            _ = RunAsync(closed.Token);
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            await FollowAsync(() => InvokeAsync(RefreshAsync), ct);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or AccessDeniedException)
        {
        }
    }

    private async Task RefreshAsync()
    {
        if (closed.IsCancellationRequested)
        {
            return;
        }

        using (ActorContext.Use((await AuthState).User.ToActor()))
        {
            try
            {
                await OnChange.InvokeAsync();
            }
            catch (Exception ex) when (ex is not (OperationCanceledException or ObjectDisposedException or AccessDeniedException))
            {
                Log.RefreshFailed(Loggers.CreateLogger(GetType()), ex);
            }
        }
    }

    public void Dispose()
    {
        closed.Cancel();
        closed.Dispose();
        GC.SuppressFinalize(this);
    }

    private static class Log
    {
        private static readonly Action<ILogger, Exception?> Failed =
            LoggerMessage.Define(LogLevel.Warning, new EventId(1, nameof(RefreshFailed)), "Odświeżenie na żywo nie powiodło się.");

        public static void RefreshFailed(ILogger logger, Exception ex) => Failed(logger, ex);
    }
}
