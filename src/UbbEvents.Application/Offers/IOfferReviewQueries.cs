using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public interface IOfferReviewQueries
{
    Task<OfferReviewPage> ListAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, int skip, int take, DateOnly today,
        CancellationToken ct = default);

    Task<OfferExport> ExportAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default);

    Task<EquipmentExport> EquipmentAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default);

    Task<OfferReviewOptions> OptionsAsync(CancellationToken ct = default);

    Task<OfferUsage> UsageAsync(OfferReviewAccess access, string userId, UsageTarget target, CancellationToken ct = default);

    Task<OfferReviewDetails?> GetAsync(int id, DateOnly today, CancellationToken ct = default);
}