using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Notifications;

[RequiresPermission(Permissions.ManageEmails)]
public sealed class SaveEmailTemplate(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(EmailTemplateInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SaveEmailTemplate>(ct))!;
        if (EmailKinds.Editable.FirstOrDefault(k => k.Code == input.Kind) is not { } kind)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        await using var work = await units.BeginAsync(ct);
        var template = await work.EmailTemplates.FindAsync(kind.Code, input.Language, ct);
        if (template is null ? input.RowVersion is not null : !work.EmailTemplates.TrySetVersion(template, input.RowVersion))
        {
            return Result.Fail(AppErrors.Concurrency);
        }

        var now = time.GetUtcNow();
        var saved = await work.ApplyAsync(
            () =>
            {
                if (template is null)
                {
                    work.EmailTemplates.Add(EmailTemplate.Create(kind, input.Language, input.Content, actor.UserId, now));
                }
                else
                {
                    template.Update(kind, input.Content, actor.UserId, now);
                }
            },
            ct);
        return saved.Error == AppErrors.DuplicateName ? Result.Fail(AppErrors.Concurrency) : saved;
    }
}