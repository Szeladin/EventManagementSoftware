using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

[SignedIn]
public sealed class SetAccountLanguage(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task ExecuteAsync(Language language, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<SetAccountLanguage>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Accounts.FindAsync(userId, ct) is { } account && account.Language != language)
        {
            account.ChangeLanguage(language);
            await work.SaveAsync(ct);
        }
    }
}
