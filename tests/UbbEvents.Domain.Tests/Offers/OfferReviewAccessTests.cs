using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Offers;

public class OfferReviewAccessTests
{
    private const string User = "user-1";
    private const int Edition = 1;
    private const int OtherEdition = 2;
    private const int Event = 10;
    private const int OtherEvent = 11;
    private const int Unit = 20;
    private const int OtherUnit = 21;

    private static RoleAccess Role(bool scoped, bool twoFactor, params string[] permissions) =>
        RoleAccess.Create(scoped ? "Koordynator" : "Koordynator główny", twoFactor, scoped, permissions);

    private static OfferReviewAccess Access(RoleAccess role, bool sessionHasTwoFactor = true, params CoordinatorScope[] scopes) =>
        OfferReviewAccess.From([role], sessionHasTwoFactor, scopes);

    [Fact]
    public void AccountWithoutPermissionsSeesNothing()
    {
        var access = OfferReviewAccess.From([RoleAccess.Create(BuiltInRoles.User, false, false, [])], true, []);

        Assert.False(access.HasAny);
        Assert.False(access.CanView(Event, Edition, Unit));
    }

    [Fact]
    public void AdministratorReviewsEverything()
    {
        var access = OfferReviewAccess.From([RoleAccess.Create(BuiltInRoles.Admin, true, false, [])], true, []);

        Assert.True(access.CanView(Event, Edition, null));
        Assert.True(access.CanDecide(Event));
        Assert.True(access.CanRecommend(Edition, Unit));
    }

    [Fact]
    public void RoleWithoutScopeDecidesEverywhere()
    {
        var access = Access(Role(scoped: false, twoFactor: false, Permissions.DecideOffers));

        Assert.True(access.CanDecide(Event));
        Assert.True(access.CanDecide(OtherEvent));
        Assert.True(access.CanView(OtherEvent, OtherEdition, null));
        Assert.False(access.CanRecommend(Edition, Unit));
    }

    [Fact]
    public void UnitScopeAllowsRecommendationOnlyInThatUnitAndEdition()
    {
        var access = Access(
            Role(scoped: true, twoFactor: false, Permissions.RecommendOffers, Permissions.DecideOffers),
            scopes: CoordinatorScope.ForUnit(User, Edition, Unit));

        Assert.True(access.CanRecommend(Edition, Unit));
        Assert.True(access.CanView(Event, Edition, Unit));
        Assert.False(access.CanRecommend(Edition, OtherUnit));
        Assert.False(access.CanRecommend(OtherEdition, Unit));
        Assert.False(access.CanDecide(Event));
        Assert.False(access.CanView(Event, Edition, OtherUnit));
    }

    [Fact]
    public void MainEventScopeAllowsDecisionOnlyInThatEvent()
    {
        var access = Access(
            Role(scoped: true, twoFactor: false, Permissions.RecommendOffers, Permissions.DecideOffers),
            scopes: CoordinatorScope.ForMainEvent(User, Event));

        Assert.True(access.CanDecide(Event));
        Assert.True(access.CanView(Event, Edition, null));
        Assert.False(access.CanDecide(OtherEvent));
        Assert.False(access.CanRecommend(Edition, Unit));
        Assert.False(access.CanView(OtherEvent, Edition, Unit));
    }

    [Fact]
    public void ScopeWithoutPermissionGivesNothing()
    {
        var access = Access(
            Role(scoped: true, twoFactor: false, Permissions.ManageDictionaries),
            scopes: [CoordinatorScope.ForMainEvent(User, Event), CoordinatorScope.ForUnit(User, Edition, Unit)]);

        Assert.False(access.HasAny);
        Assert.False(access.CanView(Event, Edition, Unit));
    }

    [Fact]
    public void ScopedRoleWithoutScopesSeesNothing()
    {
        var access = Access(Role(scoped: true, twoFactor: false, Permissions.RecommendOffers, Permissions.DecideOffers));

        Assert.True(access.HasAny);
        Assert.False(access.CanView(Event, Edition, Unit));
    }

    [Fact]
    public void OfferWithoutUnitIsNeverRecommended()
    {
        var access = Access(Role(scoped: false, twoFactor: false, Permissions.RecommendOffers));

        Assert.False(access.CanRecommend(Edition, null));
        Assert.True(access.CanView(Event, Edition, null));
    }

    [Fact]
    public void RoleRequiringTwoFactorWorksOnlyInConfirmedSession()
    {
        var role = Role(scoped: false, twoFactor: true, Permissions.DecideOffers);

        Assert.False(Access(role, sessionHasTwoFactor: false).CanDecide(Event));
        Assert.True(Access(role, sessionHasTwoFactor: true).CanDecide(Event));
    }

    [Fact]
    public void PermissionsOfSeveralRolesAddUp()
    {
        var access = OfferReviewAccess.From(
            [
                Role(scoped: true, twoFactor: false, Permissions.RecommendOffers),
                Role(scoped: false, twoFactor: false, Permissions.DecideOffers),
            ],
            true,
            [CoordinatorScope.ForUnit(User, Edition, Unit)]);

        Assert.True(access.CanRecommend(Edition, Unit));
        Assert.False(access.CanRecommend(Edition, OtherUnit));
        Assert.True(access.CanDecide(OtherEvent));
    }
}