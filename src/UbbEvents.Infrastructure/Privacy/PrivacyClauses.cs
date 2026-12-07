using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Privacy;

public sealed class PrivacyClauses(IDbContextFactory<AppDbContext> factory) : IPrivacyClauses
{
    public async Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.PrivacyClauseVersions.AsNoTracking().ToListAsync(ct);
    }
}