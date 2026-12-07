using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Audit;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Audit;

public sealed class AuditQueries(IDbContextFactory<AppDbContext> factory) : IAuditQueries
{
    public async Task<AuditEntryPage> PageAsync(
        AuditFilter filter, DateTimeOffset? since, DateTimeOffset? until, int skip, int take, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.AuditEntries.AsNoTracking();
        if (filter.Action is { } action)
        {
            query = query.Where(e => e.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            query = query.Where(e => e.EntityType == filter.EntityType);
        }

        if (since is { } start)
        {
            query = query.Where(e => e.At >= start);
        }

        if (until is { } end)
        {
            query = query.Where(e => e.At < end);
        }

        if (!string.IsNullOrWhiteSpace(filter.User))
        {
            var term = filter.User.Trim();
            var matching =
                from user in db.Users.AsNoTracking()
                join account in db.Accounts.AsNoTracking() on user.Id equals account.Id
                where user.Email!.Contains(term) || account.FirstName.Contains(term) || account.LastName.Contains(term)
                select user.Id;
            query = query.Where(e => e.UserId == term || matching.Contains(e.UserId));
        }

        var total = await query.CountAsync(ct);
        var entries = await query.OrderByDescending(e => e.Id).Skip(skip).Take(take).ToListAsync(ct);
        return new AuditEntryPage(entries, total);
    }

    public async Task<IReadOnlyDictionary<string, string>> AccountNamesAsync(IReadOnlyCollection<string> ids, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Accounts.AsNoTracking()
            .Where(a => ids.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => $"{a.FirstName} {a.LastName}".Trim(), ct);
    }

    public async Task<IReadOnlyDictionary<string, string>> RoleNamesAsync(IReadOnlyCollection<string> ids, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Roles.AsNoTracking()
            .Where(r => ids.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.Name ?? string.Empty, ct);
    }
}