using UbbEvents.Application.Common;

namespace UbbEvents.Application.Persistence;

public static class UnitOfWorkExtensions
{
    public static async Task<Result> ApplyAsync(this IUnitOfWork work, Action change, CancellationToken ct = default)
    {
        var result = Result.Try(change);
        return result.Succeeded ? await work.SaveAsync(ct) : result;
    }

    public static async Task SaveRequiredAsync(this IUnitOfWork work, CancellationToken ct = default)
    {
        var result = await work.SaveAsync(ct);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"Zapis nie powiódł się: {result.Error}.");
        }
    }
}