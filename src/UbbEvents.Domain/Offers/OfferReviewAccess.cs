using UbbEvents.Domain.Accounts;

namespace UbbEvents.Domain.Offers;

public sealed class OfferReviewAccess
{
    private readonly HashSet<int> mainEvents;
    private readonly HashSet<(int EditionId, int UnitId)> units;

    private OfferReviewAccess(
        bool recommendsEverywhere, bool decidesEverywhere, bool recommendsInScope, bool decidesInScope, bool reviewsOwn,
        HashSet<int> mainEvents, HashSet<(int, int)> units)
    {
        RecommendsEverywhere = recommendsEverywhere;
        DecidesEverywhere = decidesEverywhere;
        RecommendsInScope = recommendsInScope;
        DecidesInScope = decidesInScope;
        ReviewsOwn = reviewsOwn;
        this.mainEvents = mainEvents;
        this.units = units;
    }

    public bool RecommendsEverywhere { get; }
    public bool DecidesEverywhere { get; }
    public bool RecommendsInScope { get; }
    public bool DecidesInScope { get; }
    public bool ReviewsOwn { get; }

    public bool SeesEverything => RecommendsEverywhere || DecidesEverywhere;
    public bool HasAny => SeesEverything || RecommendsInScope || DecidesInScope;
    public IReadOnlyCollection<int> DecidedMainEvents => DecidesInScope ? mainEvents : [];
    public IReadOnlyCollection<(int EditionId, int UnitId)> RecommendedUnits => RecommendsInScope ? units : [];

    public static OfferReviewAccess From(
        IEnumerable<RoleAccess> roles, bool sessionHasTwoFactor, IEnumerable<CoordinatorScope> scopes)
    {
        var active = roles.Where(r => !r.RequiresTwoFactor || sessionHasTwoFactor).ToList();
        bool Has(string permission, bool scoped) => active.Any(r => r.IsScoped == scoped && r.Permissions.Contains(permission));

        var all = scopes.ToList();
        return new OfferReviewAccess(
            Has(Permissions.RecommendOffers, scoped: false),
            Has(Permissions.DecideOffers, scoped: false),
            Has(Permissions.RecommendOffers, scoped: true),
            Has(Permissions.DecideOffers, scoped: true),
            RoleAccess.HasAdministration(active, sessionHasTwoFactor),
            [.. all.Where(s => s.MainEventId is not null).Select(s => s.MainEventId!.Value)],
            [.. all.Where(s => s.EditionId is not null && s.UnitId is not null).Select(s => (s.EditionId!.Value, s.UnitId!.Value))]);
    }

    public bool CanRecommend(int editionId, int? unitId) =>
        unitId is int unit && (RecommendsEverywhere || (RecommendsInScope && units.Contains((editionId, unit))));

    public bool CanDecide(int mainEventId) =>
        DecidesEverywhere || (DecidesInScope && mainEvents.Contains(mainEventId));

    public bool CanView(int mainEventId, int editionId, int? unitId) =>
        SeesEverything || CanDecide(mainEventId) || CanRecommend(editionId, unitId);
}