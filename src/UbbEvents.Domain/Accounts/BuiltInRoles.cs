namespace UbbEvents.Domain.Accounts;

public sealed record BuiltInRoleDefaults(string Name, bool RequiresTwoFactor, bool IsScoped, IReadOnlyList<string> Permissions);

public static class BuiltInRoles
{
    public const string Admin = "Admin";
    public const string ChiefCoordinator = "ChiefCoordinator";
    public const string Coordinator = "Coordinator";
    public const string User = "User";

    public static readonly string[] All = [Admin, ChiefCoordinator, Coordinator, User];

    private static readonly (string Role, string Pl, string En)[] Names =
    [
        (Admin, "Administrator", "Administrator"),
        (ChiefCoordinator, "Koordynator główny", "Chief coordinator"),
        (Coordinator, "Koordynator", "Coordinator"),
        (User, "Użytkownik", "User"),
    ];

    public static readonly IReadOnlyList<BuiltInRoleDefaults> Defaults =
    [
        new(Admin, RequiresTwoFactor: true, IsScoped: false, []),
        new(ChiefCoordinator, RequiresTwoFactor: true, IsScoped: false,
            [Permissions.DecideOffers, Permissions.PlanSchedule, Permissions.ManageReservations]),
        new(Coordinator, RequiresTwoFactor: true, IsScoped: true,
            [Permissions.RecommendOffers, Permissions.DecideOffers, Permissions.PlanSchedule, Permissions.ManageReservations]),
        new(User, RequiresTwoFactor: false, IsScoped: false, []),
    ];

    public static bool IsBuiltIn(string name) => All.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool IsReserved(string name)
    {
        var plain = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return IsBuiltIn(plain) || Names.Any(n => Is(plain, n.Pl) || Is(plain, n.En));
    }

    public static string DisplayName(string name, bool english) =>
        Array.Find(Names, n => Is(name, n.Role)) is { Role: not null } found ? (english ? found.En : found.Pl) : name;

    public static bool IsLocked(string name) => Is(name, Admin) || Is(name, User);

    public static bool Is(string name, string role) => string.Equals(name, role, StringComparison.OrdinalIgnoreCase);
}