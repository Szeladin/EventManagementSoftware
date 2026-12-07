using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Accounts;

public sealed class RoleAccessCache(IDbContextFactory<AppDbContext> factory) : IRoleAccessProvider
{
    private volatile Task<Dictionary<string, RoleAccess>>? roles;

    public async ValueTask<IReadOnlyList<RoleAccess>> GetAsync(IEnumerable<string> roleNames, CancellationToken ct = default)
    {
        var loading = roles ??= LoadAsync();
        Dictionary<string, RoleAccess> all;
        try
        {
            all = await loading;
        }
        catch
        {
            roles = null;
            throw;
        }

        return [.. roleNames.Select(all.GetValueOrDefault).OfType<RoleAccess>()];
    }

    public void Invalidate() => roles = null;

    private async Task<Dictionary<string, RoleAccess>> LoadAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var stored = await db.Roles.AsNoTracking().ToListAsync();
        var permissions = (await db.RolePermissions.AsNoTracking().ToListAsync()).ToLookup(p => p.RoleId, p => p.Permission);

        return stored.ToDictionary(
            r => r.Name!,
            r => RoleAccess.Create(r.Name!, r.RequiresTwoFactor, r.IsScoped, permissions[r.Id]),
            StringComparer.OrdinalIgnoreCase);
    }
}