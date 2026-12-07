using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public interface ISlotRepository
{
    Task<Slot?> FindAsync(int offerId, int slotId, CancellationToken ct = default);

    void Add(Slot slot);

    void Remove(Slot slot);

    Task<int> CountActiveAsync(int offerId, CancellationToken ct = default);

    Task<IReadOnlyList<Slot>> ForOfferAsync(int offerId, CancellationToken ct = default);

    Task<IReadOnlyList<PlannedSlot>> OnDaysAsync(IReadOnlyCollection<DateOnly> days, int exceptOfferId, CancellationToken ct = default);

    Task<bool> InPublishedPathAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default);

    Task RemoveAllAsync(IReadOnlyCollection<Slot> slots, CancellationToken ct = default);

    Task<IReadOnlySet<int>> WithHistoryAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default);

    Task<IReadOnlyList<PlannedSlot>> OverlappingAsync(
        DateOnly day, TimeOnly startTime, TimeOnly endTime, int exceptSlotId, CancellationToken ct = default);

    Task<IReadOnlyList<SlotConflictItem>> DescribeAsync(IReadOnlyList<SlotConflict> conflicts, CancellationToken ct = default);

    Task<SlotPlace?> PlaceAsync(int locationId, CancellationToken ct = default);

    Task<int> HeldPlacesAsync(int slotId, CancellationToken ct = default);

    Task<ReservationKinds> ReservedKindsAsync(int slotId, CancellationToken ct = default);

    Task<bool> IsInPathAsync(int slotId, CancellationToken ct = default);

    Task<bool> OfferInActivePathAsync(int offerId, CancellationToken ct = default);

    Task<IReadOnlyList<Reservation>> AffectedAsync(int slotId, CancellationToken ct = default);

    Task<IReadOnlyList<PathWithTerms>> ActivePathsAsync(int slotId, CancellationToken ct = default);

    Task<string> PlaceNameAsync(int locationId, CancellationToken ct = default);

    Task<IReadOnlyList<TermLine>> TermsAsync(int offerId, CancellationToken ct = default);
}