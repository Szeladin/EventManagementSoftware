using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Notifications;

[RequiresPermission(Permissions.ManageEmails)]
public sealed class ListEmailTemplates(IEmailTemplateQueries queries, AccessGuard guard)
{
    public async Task<IReadOnlyList<EmailTemplateRow>> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListEmailTemplates>(ct);
        return await queries.ListAsync(ct);
    }
}