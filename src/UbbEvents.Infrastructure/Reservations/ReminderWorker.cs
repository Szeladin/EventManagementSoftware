using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Reservations;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Reservations;

public sealed partial class ReminderWorker(
    IServiceScopeFactory scopes, IOptions<ReminderOptions> options, TimeProvider time, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        var settings = options.Value;
        while (!stoppingToken.IsCancellationRequested)
        {
            var sent = 0;
            try
            {
                if (settings.IsSendingHour(time.GetLocalNow().Hour))
                {
                    await using var scope = scopes.CreateAsyncScope();
                    sent = await scope.ServiceProvider.GetRequiredService<SendReminders>().ExecuteAsync(settings.BatchSize, stoppingToken);
                    if (sent > 0)
                    {
                        LogSent(logger, sent);
                    }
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

            if (sent < settings.BatchSize)
            {
                await Task.Delay(TimeSpan.FromMinutes(settings.IntervalMinutes), time, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Wysłane przypomnienia o zajęciach: {Count}.")]
    private static partial void LogSent(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania przypomnień o zajęciach.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);
}