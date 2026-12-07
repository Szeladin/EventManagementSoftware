using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Notifications;

[RequiresPermission(Permissions.ManageEmails)]
public sealed class GetEmailTemplate(IEmailTemplateQueries queries, AccessGuard guard)
{
    public async Task<EmailTemplateItem?> ExecuteAsync(string kind, Language language, CancellationToken ct = default)
    {
        await guard.EnsureAsync<GetEmailTemplate>(ct);
        return EmailKinds.Editable.Any(k => k.Code == kind) ? await queries.GetAsync(kind, language, ct) : null;
    }
}