using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UbbEvents.Application.Reservations;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Reservations;

public sealed partial class WaitlistWorker(
    IServiceScopeFactory scopes, WaitlistSignal signal, TimeProvider time, ILogger<WaitlistWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var booked = await scope.ServiceProvider.GetRequiredService<ProcessWaitlist>().ExecuteAsync(stoppingToken);
                if (booked > 0)
                {
                    LogBooked(logger, booked);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogLoopError(logger, ex);
            }

            await signal.WaitAsync(Interval, time, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Rezerwacje z listy oczekujących: {Count}.")]
    private static partial void LogBooked(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania listy oczekujących.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);
}