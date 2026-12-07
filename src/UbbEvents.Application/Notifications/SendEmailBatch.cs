using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Notifications;

public sealed record EmailBatchSettings(int BatchSize, int MaxAttempts, TimeSpan DelayBetweenMessages);

public enum EmailBatchResult
{
    Idle,
    Worked,
    ServerUnavailable,
}

public sealed record EmailSendFailure(long EmailId, int Attempt, string Error);

public sealed record EmailBatchReport(
    EmailBatchResult Result, IReadOnlyList<long> Sent, IReadOnlyList<EmailSendFailure> Failed, string? ServerError = null);

[InternalOnly]
public sealed class SendEmailBatch(IUnitOfWorkFactory units, IEmailTransport transport, TimeProvider time, AccessGuard guard)
{
    public async Task<EmailBatchReport> ExecuteAsync(EmailBatchSettings settings, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SendEmailBatch>(ct);

        await using var work = await units.BeginAsync(ct);
        var batch = await work.Emails.DueAsync(time.GetUtcNow(), settings.BatchSize, ct);
        var sent = new List<long>();
        var failed = new List<EmailSendFailure>();

        foreach (var email in batch)
        {
            try
            {
                await transport.SendAsync(new EmailMessage(email.To, email.ToName, email.Subject, email.HtmlBody, email.TextBody), ct);
                email.MarkSent(time.GetUtcNow());
                sent.Add(email.Id);
            }
            catch (EmailServerUnavailableException ex)
            {
                email.NoteServerUnavailable(ex.Message);
                await work.SaveAsync(ct);
                return new EmailBatchReport(EmailBatchResult.ServerUnavailable, sent, failed, ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                email.MarkAttemptFailed(ex.Message, time.GetUtcNow(), settings.MaxAttempts);
                failed.Add(new EmailSendFailure(email.Id, email.Attempts, ex.Message));
            }

            if (!(await work.SaveAsync(ct)).Succeeded)
            {
                work.Emails.Forget(email);
            }

            if (settings.DelayBetweenMessages > TimeSpan.Zero)
            {
                await Task.Delay(settings.DelayBetweenMessages, time, ct);
            }
        }

        return new EmailBatchReport(batch.Count > 0 ? EmailBatchResult.Worked : EmailBatchResult.Idle, sent, failed);
    }
}
