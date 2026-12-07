using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public sealed record UsageTarget(DictionaryKind? Kind, int Id)
{
    public static UsageTarget Location(int id) => new(null, id);
}

public sealed record UsageTerm(DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, bool IsCancelled);

public sealed record UsageOffer(
    int Id, string Title, OfferStatus Status, string EditionNamePl, string? EditionNameEn, bool InReview, IReadOnlyList<UsageTerm> Terms);

public sealed record OfferUsage(IReadOnlyList<UsageOffer> Offers, int MoreOffers, int HiddenOffers, int Terms, int Scopes)
{
    public const int MaxOffers = 20;

    public bool IsUsed => Offers.Count + MoreOffers + HiddenOffers + Terms + Scopes > 0;
}
