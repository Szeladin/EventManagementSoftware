using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

[SignedIn]
public sealed class GetPathReservationForm(IUnitOfWorkFactory units, AccessGuard guard, TimeProvider time)
{
    public async Task<PathReservationForm?> ExecuteAsync(int pathId, CancellationToken ct = default)
    {
        var userId = await guard.SignedInAsync<GetPathReservationForm>(ct);

        await using var work = await units.BeginAsync(ct);
        if (await work.Accounts.FindAsync(userId, ct) is not { } account
            || await work.Reservations.FindPathAsync(pathId, ct) is not { Path.IsPublished: true } found
            || await work.Editions.FindByMainEventAsync(found.Path.MainEventId, ct) is not { IsPublished: true } edition)
        {
            return null;
        }

        var path = found.Path;
        var free = PathAvailability.FreePlaces(path, found.Terms);
        var kinds = await work.Reservations.HasActivePrivateOnPathAsync(userId, path.Id, ct)
            ? path.AllowedKinds.Without(ReservationKind.Private)
            : path.AllowedKinds;
        var blocker = account.IsBlocked ? ReserveBlocker.AccountBlocked
            : !path.AcceptsReservations || found.Start is not TimeOnly start ? ReserveBlocker.NotReservable
            : !ReservationRules.CanReserve(edition, path.Date, start, time.LocalNow()) ? ReserveBlocker.Closed
            : kinds == ReservationKinds.None ? ReserveBlocker.PrivateReserved
            : free == 0 ? ReserveBlocker.Full
            : ReserveBlocker.None;
        var mine = (await work.Reservations.ActiveOnPathAsync(path.Id, ct)).Count(r => r.UserId == userId);

        return new PathReservationForm(
            path.Id,
            path.NamePl,
            path.NameEn,
            path.Date,
            found.Start,
            found.End,
            path.MeetingPoint,
            path.Mode,
            free,
            kinds,
            mine,
            ReservationRules.LastChangeDay(path.Date, edition.ChangeDeadlineDays),
            blocker);
    }
}