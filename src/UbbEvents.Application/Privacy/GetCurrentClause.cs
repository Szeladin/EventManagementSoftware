using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

public sealed record ClauseView(int Id, int VersionNo, string ContentPl, string? ContentEn, DateOnly ValidFrom);

[Anonymous]
public sealed class GetCurrentClause(IPrivacyClauses clauses, TimeProvider time)
{
    public async Task<ClauseView?> ExecuteAsync(CancellationToken ct = default) =>
        PrivacyClauseVersion.Current(await clauses.ListVersionsAsync(ct), time.Today()) is { } current
            ? new ClauseView(current.Id, current.VersionNo, current.ContentPl, current.ContentEn, current.ValidFrom)
            : null;
}
