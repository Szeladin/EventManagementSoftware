using Microsoft.EntityFrameworkCore;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Identity;

public static class AccountStatus
{
    public static Task<bool> IsBlockedAsync(this AppDbContext db, string userId, CancellationToken ct = default) =>
        db.Accounts.AnyAsync(a => a.Id == userId && a.IsBlocked, ct);
}
