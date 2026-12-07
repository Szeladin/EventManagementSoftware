using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Editions;

[RequiresPermission(Permissions.ManageEditions)]
public sealed class SetTimeWindows(IUnitOfWorkFactory units, AccessGuard guard)
{
    public async Task<Result<IReadOnlyList<TimeWindowWarning>>> ExecuteAsync(TimeWindowsInput input, CancellationToken ct = default)
    {
        await guard.EnsureAsync<SetTimeWindows>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Editions.FindAsync(input.EditionId, ct) is not { } edition)
        {
            return Result.Fail<IReadOnlyList<TimeWindowWarning>>(AppErrors.NotFound);
        }

        var saved = await work.ApplyAsync(
            () =>
            {
                Set(edition, TimeWindowKind.OfferSubmission, input.OfferSubmission);
                Set(edition, TimeWindowKind.Approval, input.Approval);
                Set(edition, TimeWindowKind.Registration, input.Registration);
            },
            ct);
        return saved.Succeeded ? Result.Ok(edition.GetTimeWindowWarnings()) : Result.Fail<IReadOnlyList<TimeWindowWarning>>(saved.Error!);
    }

    private static void Set(Edition edition, TimeWindowKind kind, WindowDates? dates)
    {
        if (dates is null)
        {
            edition.ClearTimeWindow(kind);
        }
        else
        {
            edition.SetTimeWindow(kind, dates.OpensOn, dates.ClosesOn);
        }
    }
}