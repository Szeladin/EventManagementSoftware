namespace UbbEvents.Domain.Accounts;

public sealed record PermissionInfo(string Key, string Group);

public static class Permissions
{
    public const string ManageEditions = "editions.manage";
    public const string ManageLocations = "locations.manage";
    public const string ManageDictionaries = "dictionaries.manage";
    public const string ManageEmails = "emails.manage";
    public const string RecommendOffers = "offers.recommend";
    public const string DecideOffers = "offers.decide";
    public const string PlanSchedule = "schedule.plan";
    public const string ManageReservations = "reservations.manage";

    public const string OffersGroup = "Offers";
    public const string ConfigurationGroup = "Configuration";
    public const string NotificationsGroup = "Notifications";

    public static readonly IReadOnlyList<PermissionInfo> All =
    [
        new(RecommendOffers, OffersGroup),
        new(DecideOffers, OffersGroup),
        new(PlanSchedule, OffersGroup),
        new(ManageReservations, OffersGroup),
        new(ManageEditions, ConfigurationGroup),
        new(ManageLocations, ConfigurationGroup),
        new(ManageDictionaries, ConfigurationGroup),
        new(ManageEmails, NotificationsGroup),
    ];

    public static bool IsKnown(string key) => All.Any(p => p.Key == key);
}