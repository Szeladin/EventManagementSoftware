using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Programme;

[Anonymous]
public sealed class GetProgramPath(IProgramQueries queries, TimeProvider time)
{
    public async Task<ProgramPathPage?> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var now = time.LocalNow();
        return await queries.PathAsync(pathId, DateOnly.FromDateTime(now), ct) is { } page
            ? page with { CanReserve = page.Path.CanReserveOn(page.Registration, now) }
            : null;
    }
}