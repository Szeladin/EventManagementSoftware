using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using UbbEvents.Application.Schedule;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Schedule;

public sealed partial class OfferCompletionWorker(
    IServiceScopeFactory scopes, TimeProvider time, ILogger<OfferCompletionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        while (!stoppingToken.IsCancellationRequested)
        {
            var completed = 0;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                completed = await scope.ServiceProvider.GetRequiredService<CompleteFinishedOffers>().ExecuteAsync(stoppingToken);
                if (completed > 0)
                {
                    LogCompleted(logger, completed);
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

            if (completed < CompleteFinishedOffers.BatchSize)
            {
                await Task.Delay(Interval, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Oferty oznaczone jako zrealizowane: {Count}.")]
    private static partial void LogCompleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania kończącego oferty.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);
}