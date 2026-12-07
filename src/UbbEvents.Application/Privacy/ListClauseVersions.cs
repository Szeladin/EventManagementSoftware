using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

[RequiresAdmin]
public sealed class ListClauseVersions(IPrivacyClauses clauses, AccessGuard guard, TimeProvider time)
{
    public async Task<IReadOnlyList<ClauseVersionItem>> ExecuteAsync(CancellationToken ct = default)
    {
        await guard.EnsureAsync<ListClauseVersions>(ct);

        var today = time.Today();
        var versions = await clauses.ListVersionsAsync(ct);
        var current = PrivacyClauseVersion.Current(versions, today);
        return [.. versions
            .OrderByDescending(v => v.VersionNo)
            .Select(v => new ClauseVersionItem(
                v.VersionNo, v.ContentPl, v.ContentEn, v.ValidFrom, v.CreatedAt, StateOf(v, current, today), v.HasPlaceholders))];
    }

    private static ClauseState StateOf(PrivacyClauseVersion version, PrivacyClauseVersion? current, DateOnly today) =>
        version.VersionNo == current?.VersionNo ? ClauseState.Current
        : version.IsInForce(today) ? ClauseState.Past
        : ClauseState.Planned;
}
