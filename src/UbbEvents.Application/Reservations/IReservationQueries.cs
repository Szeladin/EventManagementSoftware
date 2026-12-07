namespace UbbEvents.Application.Reservations;

public interface IReservationQueries
{
    Task<IReadOnlyList<MyReservationRow>> MineAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<MyWaitlistRow>> MyWaitlistAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<PanelTermRow>> TermsAsync(int mainEventId, CancellationToken ct = default);

    Task<PanelTerm?> TermAsync(int slotId, CancellationToken ct = default);

    Task<IReadOnlyList<PanelPathRow>> PathsAsync(int mainEventId, CancellationToken ct = default);

    Task<PanelPath?> PathAsync(int pathId, CancellationToken ct = default);
}