using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class AccountRepository(AppDbContext db) : IAccountRepository
{
    public Task<Account?> FindAsync(string userId, CancellationToken ct = default) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Id == userId, ct);
}
