using UbbEvents.Application.Accounts;

namespace UbbEvents.Web.Security.BotProtection;

public sealed class HumanVerification(IHttpContextAccessor accessor, FailedLogins failedLogins, IBotProtection botProtection)
    : IHumanVerification
{
    public bool LockedOut(string email) => accessor.HttpContext is { } context && failedLogins.LockedOut(context, email);

    public bool Required(string email) => accessor.HttpContext is { } context && failedLogins.RequireCaptcha(context, email);

    public void RecordFailure(string email)
    {
        if (accessor.HttpContext is { } context)
        {
            failedLogins.Record(context, email);
        }
    }

    public void RecordSuccess(string email)
    {
        if (accessor.HttpContext is { } context)
        {
            failedLogins.Succeeded(context, email);
        }
    }

    public async Task<bool> PassedAsync(CancellationToken ct = default) =>
        accessor.HttpContext is { } context && await botProtection.ValidateAsync(context);
}
