using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Accounts;

public sealed record SetAccountRolesInput(string UserId, IReadOnlyCollection<string> Roles);

[RequiresAdmin]
public sealed class SetAccountRoles(
    IAccountDirectory directory, IAccessChanges changes, IRoleAccessProvider access, IAccountIdentity identity, AccountEmails emails,
    IAccountLinks links, AccessGuard guard)
{
    public async Task<Result> ExecuteAsync(SetAccountRolesInput input, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<SetAccountRoles>(ct))!;

        await using var adminLock = await directory.LockAdminChangesAsync(ct);
        if (await directory.GetAsync(input.UserId, ct) is not { } account)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var known = await directory.ListRolesAsync(ct);
        if (input.Roles.Any(name => !known.Any(role => BuiltInRoles.Is(role.Name, name))))
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var anotherAdmin = await directory.AnotherActiveAdminExistsAsync(input.UserId, ct);
        var planned = Result.Try(() => AccountRules.PlanRoles(actor.UserId == input.UserId, account.Roles, input.Roles, anotherAdmin));
        if (!planned.Succeeded)
        {
            return Result.Fail(planned.Error!);
        }

        var result = await directory.SetRolesAsync(input.UserId, planned.Value!, ct);
        if (result.Succeeded)
        {
            changes.NotifyUser(input.UserId, sessionEnded: false);
            await AnnouncePanelAsync(account, planned.Value!, ct);
        }

        return result;
    }

    private async Task AnnouncePanelAsync(AccountListItem account, IEnumerable<string> roles, CancellationToken ct)
    {
        if (account.IsBlocked || RoleAccess.OpensPanel(await access.GetAsync(account.Roles, ct)))
        {
            return;
        }

        var granted = (await access.GetAsync(roles, ct)).Where(r => r.Permissions.Count > 0).Select(r => r.Name).Order().ToList();
        if (granted.Count == 0 || await identity.FindAsync(account.Id, ct) is not { } profile)
        {
            return;
        }

        var english = profile.Language == Language.En;
        var names = string.Join(", ", granted.Select(name => BuiltInRoles.DisplayName(name, english)));
        await emails.SendAsync(profile, EmailKinds.PanelAccess, links.Panel(), [names], ct);
    }
}
