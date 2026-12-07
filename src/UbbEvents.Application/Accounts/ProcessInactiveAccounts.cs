using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Configuration;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

public sealed record InactiveAccountFailure(string UserId, Exception Error);

public sealed record InactiveAccountsResult(int Deleted, int Warned, IReadOnlyList<InactiveAccountFailure> Failures);

public interface IInactiveAccounts
{
    Task<IReadOnlyList<string>> ToWarnAsync(DateTimeOffset inactiveBefore, DateOnly today, int limit, CancellationToken ct = default);

    Task<IReadOnlyList<string>> ToDeleteAsync(DateTimeOffset warnedBefore, DateOnly today, int limit, CancellationToken ct = default);

    Task<bool> MayDeleteAsync(string userId, DateTimeOffset warnedBefore, DateOnly today, CancellationToken ct = default);
}

[InternalOnly]
public sealed class ProcessInactiveAccounts(
    IInactiveAccounts candidates, IAccountIdentity identity, IEmailComposer composer, IAccountLinks links, IUnitOfWorkFactory units,
    TimeProvider time, AccessGuard guard)
{
    public const int BatchSize = 50;

    public async Task<InactiveAccountsResult> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ProcessInactiveAccounts>(ct);

        AppSettings settings;
        await using (var work = await units.BeginAsync(ct))
        {
            settings = await work.Settings.GetAsync(ct);
        }

        var now = time.GetUtcNow();
        var today = time.Today();

        var failures = new List<InactiveAccountFailure>();
        var warnedBefore = settings.WarnedBefore(now);
        var deleted = await ForEachAsync(
            await candidates.ToDeleteAsync(warnedBefore, today, BatchSize, ct),
            userId => DeleteAsync(userId, warnedBefore, today, ct), failures, ct);
        var warned = await ForEachAsync(
            await candidates.ToWarnAsync(settings.InactiveBefore(now), today, BatchSize, ct),
            userId => WarnAsync(userId, settings.DeletionDate(today), now, ct), failures, ct);

        return new InactiveAccountsResult(deleted, warned, failures);
    }

    private static async Task<int> ForEachAsync(
        IReadOnlyList<string> userIds, Func<string, Task<bool>> action, List<InactiveAccountFailure> failures, CancellationToken ct)
    {
        var done = 0;
        foreach (var userId in userIds)
        {
            try
            {
                if (await action(userId))
                {
                    done++;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                failures.Add(new InactiveAccountFailure(userId, ex));
            }
        }

        return done;
    }

    private async Task<bool> DeleteAsync(string userId, DateTimeOffset warnedBefore, DateOnly today, CancellationToken ct)
    {
        if (!await candidates.MayDeleteAsync(userId, warnedBefore, today, ct))
        {
            return false;
        }

        await identity.DeleteAsync(userId, ct);
        return true;
    }

    private async Task<bool> WarnAsync(string userId, DateOnly deletionDate, DateTimeOffset now, CancellationToken ct)
    {
        if (await identity.FindAsync(userId, ct) is not { } profile)
        {
            return false;
        }

        var recipient = new EmailRecipient(profile.Email, profile.FirstName, profile.LastName, profile.Language);
        var message = await composer.ComposeAsync(
            new EmailRequest(recipient, EmailKinds.AccountInactive, links.SignIn(), Values: [deletionDate]), ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Accounts.FindAsync(userId, ct) is not { } account)
        {
            return false;
        }

        account.WarnInactivity(now);
        work.Emails.Enqueue(message, now);
        return (await work.SaveAsync(ct)).Succeeded;
    }
}