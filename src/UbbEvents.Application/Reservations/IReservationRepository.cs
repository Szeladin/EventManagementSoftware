using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

public interface IReservationRepository
{
    Task<Reservation?> FindAsync(int id, CancellationToken ct = default);

    Task<SlotToReserve?> FindSlotAsync(int slotId, CancellationToken ct = default);

    Task<SlotToReserve?> FindAnySlotAsync(int slotId, CancellationToken ct = default);

    Task<int> CountActiveAsync(string userId, int slotId, CancellationToken ct = default);

    Task<bool> HasActivePrivateOnSlotAsync(string userId, int slotId, CancellationToken ct = default);

    Task<bool> HasActivePrivateOnPathAsync(string userId, int pathId, CancellationToken ct = default);

    void Add(Reservation reservation);

    Task<bool> TryTakeSlotPlacesAsync(int slotId, int places, CancellationToken ct = default);

    Task ReturnSlotPlacesAsync(int slotId, int places, CancellationToken ct = default);

    Task<PathToReserve?> FindPathAsync(int pathId, CancellationToken ct = default);

    Task<bool> TryTakePathPlacesAsync(
        int pathId, int places, bool firstBooking, IReadOnlyCollection<int> slotIds, CancellationToken ct = default);

    Task ReturnPathPlacesAsync(int pathId, int places, IReadOnlyCollection<int> slotIds, CancellationToken ct = default);

    Task<IReadOnlyList<Reservation>> ActiveOnPathAsync(int pathId, CancellationToken ct = default);

    Task<IReadOnlyList<ReminderCandidate>> ReminderCandidatesAsync(DateOnly today, CancellationToken ct = default);
}