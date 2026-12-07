using UbbEvents.Application.Common;
using UbbEvents.Application.Security;

namespace UbbEvents.Application.Programme;

[Anonymous]
public sealed class ListPublicEditions(IProgramQueries queries, TimeProvider time)
{
    public Task<IReadOnlyList<PublicEdition>> ExecuteAsync(CancellationToken ct = default) =>
        queries.CurrentEditionsAsync(time.Today(), ct);
}