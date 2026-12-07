namespace UbbEvents.Application.Audit;

public static class AuditEntities
{
    public const string Offer = "Offer";
    public const string OfferLeader = "OfferLeader";
    public const string OfferEquipment = "OfferEquipment";
    public const string Slot = "Slot";
    public const string Path = "Path";
    public const string PathSlot = "PathSlot";
    public const string PathPoint = "PathPoint";
    public const string Reservation = "Reservation";
    public const string Edition = "Edition";
    public const string MainEvent = "MainEvent";
    public const string TimeWindow = "TimeWindow";
    public const string Building = "Building";
    public const string Location = "Location";
    public const string Unit = "Unit";
    public const string ScienceField = "ScienceField";
    public const string ActivityType = "ActivityType";
    public const string TargetGroup = "TargetGroup";
    public const string EquipmentType = "EquipmentType";
    public const string Settings = "Settings";
    public const string EmailTemplate = "EmailTemplate";
    public const string Role = "Role";
    public const string RolePermission = "RolePermission";
    public const string CoordinatorScope = "CoordinatorScope";
    public const string Account = "Account";
    public const string ClauseVersion = "ClauseVersion";
    public const string Image = "Image";

    public static readonly IReadOnlyList<string> All =
    [
        Account, Role, RolePermission, CoordinatorScope, Offer, OfferLeader, OfferEquipment, Slot, Path, PathSlot, PathPoint, Reservation,
        Edition, MainEvent, TimeWindow, Building, Location, Unit, ScienceField, ActivityType, TargetGroup, EquipmentType,
        Settings, EmailTemplate, ClauseVersion, Image,
    ];

    public static readonly IReadOnlyList<string> AccountFields = ["UserId", "AuthorId", "RecommendedById", "DecidedById", "CreatedById"];
    public const string RoleField = "RoleId";
}