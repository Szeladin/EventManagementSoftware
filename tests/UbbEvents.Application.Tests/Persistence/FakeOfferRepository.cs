using UbbEvents.Application.Offers;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeOfferRepository : IOfferRepository
{
    public const string CurrentVersion = "v1";

    private readonly Dictionary<int, Offer> stored = [];

    public List<Offer> Added { get; } = [];

    public List<Offer> Removed { get; } = [];

    public Dictionary<int, OfferChangeRequest> Pending { get; } = [];
    public List<OfferChangeRequest> AddedChanges { get; } = [];
    public Task<IReadOnlyList<Offer>> FinishedAsync(DateOnly day, TimeOnly timeOfDay, int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Offer>>([]);

    public Offer Store(int id, Offer offer)
    {
        stored[id] = offer.WithId(id);
        return offer;
    }

    public Task<Offer?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(stored.GetValueOrDefault(id));

    public Task<Offer?> FindMineAsync(int id, string authorId, CancellationToken ct = default) =>
        Task.FromResult(stored.TryGetValue(id, out var offer) && offer.AuthorId == authorId ? offer : null);

    public bool TrySetVersion(Offer offer, string? rowVersion) => rowVersion == CurrentVersion;

    public void Add(Offer offer) => Added.Add(offer);

    public void Remove(Offer offer) => Removed.Add(offer);

    public Task<OfferChangeRequest?> FindPendingChangeAsync(int offerId, CancellationToken ct = default) =>
        Task.FromResult(Pending.GetValueOrDefault(offerId));

    public void AddChange(OfferChangeRequest request) => AddedChanges.Add(request);
}