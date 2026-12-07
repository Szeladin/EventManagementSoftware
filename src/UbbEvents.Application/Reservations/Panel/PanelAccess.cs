using UbbEvents.Application.Accounts;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

internal static class PanelAccess
{
    public static async Task<MainEventAccess> LoadAsync(IUnitOfWork work, IRoleAccessProvider roles, Actor actor, CancellationToken ct)
    {
        var scopes = await work.Scopes.ListForAsync(actor.UserId, ct);
        return ReservationAccess.From(await roles.GetAsync(actor.Roles, ct), actor.HasTwoFactor, scopes);
    }

    public static async Task<PanelBooking?> FindAsync(IUnitOfWork work, MainEventAccess access, int reservationId, CancellationToken ct)
    {
        if (await work.Reservations.FindAsync(reservationId, ct) is not { } reservation)
        {
            return null;
        }

        if (reservation.SlotId is int slotId)
        {
            return await work.Reservations.FindSlotAsync(slotId, ct) is { } slot && access.Covers(slot.MainEventId)
                ? new PanelBooking(reservation, slot, null)
                : null;
        }

        return reservation.PathId is int pathId
            && await work.Reservations.FindPathAsync(pathId, ct) is { } path && access.Covers(path.Path.MainEventId)
            ? new PanelBooking(reservation, null, path)
            : null;
    }
}

internal sealed record PanelBooking(Reservation Reservation, SlotToReserve? Slot, PathToReserve? Path)
{
    public bool TargetCancelled => Slot is not null ? Slot.Slot.IsCancelled : !Path!.Path.IsActive;

    public string CancelledError => Slot is not null ? DomainErrors.SlotCancelled : DomainErrors.PathCancelled;

    public EmailReservationTerm EmailTerm => Slot is not null
        ? ReservationEmails.Term(Slot, Reservation)
        : ReservationEmails.ForPath(Path!, Reservation.Places);

    public Task<bool> TryTakeAsync(IUnitOfWork work, int places, CancellationToken ct) => Slot is not null
        ? work.Reservations.TryTakeSlotPlacesAsync(Slot.Slot.Id, places, ct)
        : work.Reservations.TryTakePathPlacesAsync(Path!.Path.Id, places, firstBooking: false, Path.CountingSlots, ct);

    public Task ReturnAsync(IUnitOfWork work, int places, CancellationToken ct) => Slot is not null
        ? work.Reservations.ReturnSlotPlacesAsync(Slot.Slot.Id, places, ct)
        : work.Reservations.ReturnPathPlacesAsync(Path!.Path.Id, places, Path.CountingSlots, ct);
}