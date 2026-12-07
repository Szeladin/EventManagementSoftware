using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public enum PanelNotice
{
    None,
    SetUpTwoFactor,
    SignInWithCode,
}

[Anonymous]
public sealed class GetPanelNotice(IAccountIdentity identity, IRoleAccessProvider access, ICurrentActor current)
{
    public async Task<PanelNotice> ExecuteAsync(CancellationToken ct = default)
    {
        if (current.Current is not { HasTwoFactor: false } actor
            || !RoleAccess.PanelNeedsTwoFactor(await access.GetAsync(actor.Roles, ct))
            || await identity.AuthenticatorStateAsync(actor.UserId, ct) is not { } state)
        {
            return PanelNotice.None;
        }

        return state.Enabled ? PanelNotice.SignInWithCode : PanelNotice.SetUpTwoFactor;
    }
}
