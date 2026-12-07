using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Notifications;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Notifications;

public sealed partial class EmailOutboxWorker(
    IServiceScopeFactory scopes,
    IOptionsMonitor<EmailOptions> options,
    TimeProvider time,
    ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    private DateTimeOffset lastCleanup = DateTimeOffset.MinValue;
    private bool warnedNotConfigured;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        while (!stoppingToken.IsCancellationRequested)
        {
            var o = options.CurrentValue;
            var result = EmailBatchResult.Idle;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                result = await SendAsync(scope.ServiceProvider, o, stoppingToken);
                await CleanupAsync(scope.ServiceProvider, o, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogLoopError(logger, ex);
            }

            if (result != EmailBatchResult.Worked)
            {
                var pause = result == EmailBatchResult.ServerUnavailable ? o.ServerUnavailablePauseSeconds : o.PollIntervalSeconds;
                await Task.Delay(TimeSpan.FromSeconds(pause), time, stoppingToken)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task<EmailBatchResult> SendAsync(IServiceProvider services, EmailOptions o, CancellationToken ct)
    {
        if (!services.GetRequiredService<IEmailTransport>().IsConfigured)
        {
            if (!warnedNotConfigured)
            {
                LogNotConfigured(logger);
                warnedNotConfigured = true;
            }

            return EmailBatchResult.Idle;
        }

        warnedNotConfigured = false;
        var settings = new EmailBatchSettings(o.BatchSize, o.MaxAttempts, TimeSpan.FromMilliseconds(o.DelayBetweenMessagesMs));
        var report = await services.GetRequiredService<SendEmailBatch>().ExecuteAsync(settings, ct);
        Log(report);
        return report.Result;
    }

    private void Log(EmailBatchReport report)
    {
        foreach (var id in report.Sent)
        {
            LogSent(logger, id);
        }

        foreach (var failure in report.Failed)
        {
            LogSendFailed(logger, failure.EmailId, failure.Attempt, failure.Error);
        }

        if (report.ServerError is { } error)
        {
            LogServerUnavailable(logger, error);
        }
    }

    private async Task CleanupAsync(IServiceProvider services, EmailOptions o, CancellationToken ct)
    {
        if (time.GetUtcNow() - lastCleanup < TimeSpan.FromHours(1))
        {
            return;
        }

        lastCleanup = time.GetUtcNow();
        var removed = await services.GetRequiredService<CleanupEmails>().ExecuteAsync(o.KeepSentDays, o.KeepFailedDays, ct);
        if (removed > 0)
        {
            LogCleanup(logger, removed);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Wysyłka e-maili wyłączona: brak Email:Host albo Email:FromAddress. Wiadomości czekają w kolejce.")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania wysyłki e-maili.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Information, Message = "Usunięto {Count} starych e-maili.")]
    private static partial void LogCleanup(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Wysłano e-mail {EmailId}.")]
    private static partial void LogSent(ILogger logger, long emailId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Nie udało się wysłać e-maila {EmailId} (próba {Attempt}): {Error}")]
    private static partial void LogSendFailed(ILogger logger, long emailId, int attempt, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Serwer poczty niedostępny: {Error}")]
    private static partial void LogServerUnavailable(ILogger logger, string error);
}