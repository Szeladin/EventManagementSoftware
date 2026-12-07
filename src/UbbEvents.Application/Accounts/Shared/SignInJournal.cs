using UbbEvents.Application.Audit;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Accounts;

public sealed class SignInJournal(IUnitOfWorkFactory units, TimeProvider time)
{
    public async Task SucceededAsync(string userId, string method, CancellationToken ct = default)
    {
        await using var work = await units.BeginAsync(ct);
        (await work.Accounts.FindAsync(userId, ct))?.RecordSignIn(time.GetUtcNow());
        Add(work, userId, AuditAction.Login, userId, AuditChanges.Details(("Method", method)));
        await work.SaveAsync(ct);
    }

    public async Task FailedAsync(string userId, string method, SignInStatus status, CancellationToken ct = default)
    {
        await using var work = await units.BeginAsync(ct);
        Add(work, null, AuditAction.LoginFailed, userId, AuditChanges.Details(("Method", method), ("Reason", Reason(status))));
        await work.SaveAsync(ct);
    }

    private static string Reason(SignInStatus status) => status switch
    {
        SignInStatus.LockedOut => "LockedOut",
        SignInStatus.NotAllowed => "NotAllowed",
        _ => "WrongCredentials",
    };

    private void Add(IUnitOfWork work, string? author, AuditAction action, string userId, IReadOnlyList<AuditChange> details) =>
        work.AuditLog.Add(AuditEntry.Create(time.GetUtcNow(), author, action, AuditEntities.Account, userId, details));
}
