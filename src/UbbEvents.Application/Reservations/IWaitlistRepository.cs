using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Reservations;

public interface IWaitlistRepository
{
    Task<WaitlistEntry?> FindAsync(int id, CancellationToken ct = default);

    Task<WaitlistEntry?> FindWaitingAsync(string userId, int slotId, CancellationToken ct = default);

    Task<IReadOnlyList<WaitlistEntry>> WaitingForSlotAsync(int slotId, CancellationToken ct = default);

    Task<IReadOnlyList<int>> SlotsWithWaitingAsync(int limit, CancellationToken ct = default);

    void Add(WaitlistEntry entry);
}