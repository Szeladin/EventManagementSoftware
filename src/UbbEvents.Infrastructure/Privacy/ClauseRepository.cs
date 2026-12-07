using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Privacy;

public sealed class ClauseRepository(AppDbContext db) : IClauseRepository
{
    public async Task<int> LastNumberAsync(CancellationToken ct = default) =>
        await db.PrivacyClauseVersions.MaxAsync(v => (int?)v.VersionNo, ct) ?? 0;

    public void Add(PrivacyClauseVersion version) => db.PrivacyClauseVersions.Add(version);
}
