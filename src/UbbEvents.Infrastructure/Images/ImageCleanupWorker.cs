using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Images;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Images;

public sealed partial class ImageCleanupWorker(
    IServiceScopeFactory scopes,
    IOptionsMonitor<ImageOptions> options,
    TimeProvider time,
    ILogger<ImageCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        while (!stoppingToken.IsCancellationRequested)
        {
            var removed = 0;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                removed = await scope.ServiceProvider.GetRequiredService<CleanupImages>().ExecuteAsync(stoppingToken);
                if (removed > 0)
                {
                    LogRemoved(logger, removed);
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

            if (removed < CleanupImages.BatchSize)
            {
                await Task.Delay(TimeSpan.FromMinutes(Math.Max(1, options.CurrentValue.CleanupMinutes)), time, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Usunięto nieużywane zdjęcia: {Count}.")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania usuwającego nieużywane zdjęcia.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);
}