using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public interface IAccountRepository
{
    Task<Account?> FindAsync(string userId, CancellationToken ct = default);
}
