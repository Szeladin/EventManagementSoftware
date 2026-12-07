using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Privacy;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.Infrastructure.Privacy;

public sealed partial class PrivacyWorker(
    IServiceScopeFactory scopes, IOptions<PrivacyOptions> options, TimeProvider time, ILogger<PrivacyWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var system = ActorContext.UseSystem();
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var result = await scope.ServiceProvider.GetRequiredService<RunRetention>().ExecuteAsync(stoppingToken);
                if (result.AuditEntriesDeleted > 0 || result.EditionsAnonymized > 0)
                {
                    LogDone(logger, result.AuditEntriesDeleted, result.EditionsAnonymized);
                }

                var accounts = await scope.ServiceProvider.GetRequiredService<ProcessInactiveAccounts>().ExecuteAsync(stoppingToken);
                if (accounts.Deleted > 0 || accounts.Warned > 0)
                {
                    LogAccounts(logger, accounts.Deleted, accounts.Warned);
                }

                foreach (var failure in accounts.Failures)
                {
                    LogAccountError(logger, failure.Error, failure.UserId);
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

            await Task.Delay(TimeSpan.FromMinutes(settings.IntervalMinutes), time, stoppingToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retencja: usunięte wpisy dziennika {Entries}, zanonimizowane edycje {Editions}.")]
    private static partial void LogDone(ILogger logger, int entries, int editions);

    [LoggerMessage(Level = LogLevel.Information, Message = "Nieaktywne konta: usunięte {Deleted}, ostrzeżone {Warned}.")]
    private static partial void LogAccounts(ILogger logger, int deleted, int warned);

    [LoggerMessage(Level = LogLevel.Error, Message = "Nieaktywne konto {UserId}: nie udało się usunąć lub ostrzec.")]
    private static partial void LogAccountError(ILogger logger, Exception ex, string userId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Błąd zadania retencji danych.")]
    private static partial void LogLoopError(ILogger logger, Exception ex);
}