using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Notifications;

[RequiresPermission(Permissions.ManageEmails)]
public sealed class ResetEmailTemplate(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(string kind, Language language, string? rowVersion, CancellationToken ct = default)
    {
        await guard.EnsureAsync<ResetEmailTemplate>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.EmailTemplates.FindAsync(kind, language, ct) is not { } template)
        {
            return Result.Success;
        }

        if (!work.EmailTemplates.TrySetVersion(template, rowVersion))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        work.EmailTemplates.Remove(template);
        return await work.SaveAsync(ct);
    }
}