using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public interface IOfferRepository
{
    Task<Offer?> FindMineAsync(int id, string authorId, CancellationToken ct = default);

    Task<Offer?> FindAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<Offer>> FinishedAsync(DateOnly day, TimeOnly timeOfDay, int take, CancellationToken ct = default);

    bool TrySetVersion(Offer offer, string? rowVersion);

    void Add(Offer offer);

    void Remove(Offer offer);

    Task<OfferChangeRequest?> FindPendingChangeAsync(int offerId, CancellationToken ct = default);

    void AddChange(OfferChangeRequest request);
}