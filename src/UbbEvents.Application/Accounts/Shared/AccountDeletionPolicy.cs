using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public sealed class AccountDeletionPolicy(IAccountDirectory directory)
{
    public async Task<Result> CheckAsync(string userId, CancellationToken ct = default)
    {
        if (await directory.GetAsync(userId, ct) is not { } account)
        {
            return Result.Fail(AppErrors.NotFound);
        }

        var isAdmin = account.Roles.Any(name => BuiltInRoles.Is(name, BuiltInRoles.Admin));
        var anotherAdmin = isAdmin && await directory.AnotherActiveAdminExistsAsync(userId, ct);
        return Result.Try(() => AccountRules.EnsureCanDeleteOwnAccount(isAdmin, anotherAdmin));
    }
}
