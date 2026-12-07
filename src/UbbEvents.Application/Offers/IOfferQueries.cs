namespace UbbEvents.Application.Offers;

public interface IOfferQueries
{
    Task<IReadOnlyList<MyOfferListItem>> ListMineAsync(string authorId, CancellationToken ct = default);

    Task<bool> SubmissionOpenAsync(DateOnly today, CancellationToken ct = default);

    Task<OfferDetails?> GetMineAsync(int id, string authorId, DateOnly today, CancellationToken ct = default);

    Task<OfferFormOptions> FormOptionsAsync(int? offerId, string authorId, DateOnly today, CancellationToken ct = default);
}