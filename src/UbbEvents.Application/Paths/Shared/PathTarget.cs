using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

internal static class PathTarget
{
    public static async Task<EducationPath?> FindAsync(IUnitOfWork work, MainEventAccess access, int pathId, CancellationToken ct) =>
        await work.Paths.FindAsync(pathId, ct) is { } path && access.Covers(path.MainEventId) ? path : null;

    public static async Task<IReadOnlyList<PathTerm>> TermsOfAsync(IUnitOfWork work, EducationPath path, CancellationToken ct) =>
        await work.Paths.TermsAsync([.. path.Slots.Select(s => s.SlotId)], ct);
}