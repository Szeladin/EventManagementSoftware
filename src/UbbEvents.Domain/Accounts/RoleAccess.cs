namespace UbbEvents.Domain.Accounts;

public sealed record RoleAccess
{
    private RoleAccess(string name, bool requiresTwoFactor, bool isScoped, IReadOnlySet<string> permissions)
    {
        Name = name;
        RequiresTwoFactor = requiresTwoFactor;
        IsScoped = isScoped;
        Permissions = permissions;
    }

    public string Name { get; }
    public bool RequiresTwoFactor { get; }
    public bool IsScoped { get; }
    public IReadOnlySet<string> Permissions { get; }

    public static RoleAccess Create(string name, bool requiresTwoFactor, bool isScoped, IEnumerable<string> permissions)
    {
        if (BuiltInRoles.Is(name, BuiltInRoles.Admin))
        {
            return new RoleAccess(name, true, false, Accounts.Permissions.All.Select(p => p.Key).ToHashSet());
        }

        if (BuiltInRoles.Is(name, BuiltInRoles.User))
        {
            return new RoleAccess(name, false, false, new HashSet<string>());
        }

        return new RoleAccess(name, requiresTwoFactor, isScoped, permissions.Where(Accounts.Permissions.IsKnown).ToHashSet());
    }

    public static bool HasPermission(IEnumerable<RoleAccess> roles, string permission, bool sessionHasTwoFactor) =>
        roles.Any(r => r.Permissions.Contains(permission) && (!r.RequiresTwoFactor || sessionHasTwoFactor));

    public static bool HasPanelAccess(IEnumerable<RoleAccess> roles, bool sessionHasTwoFactor) =>
        roles.Any(r => r.Permissions.Count > 0 && (!r.RequiresTwoFactor || sessionHasTwoFactor));

    public static bool OpensPanel(IEnumerable<RoleAccess> roles) => roles.Any(r => r.Permissions.Count > 0);

    public static bool PanelNeedsTwoFactor(IEnumerable<RoleAccess> roles) => roles.Any(r => r.Permissions.Count > 0 && r.RequiresTwoFactor);

    public static bool HasAdministration(IEnumerable<RoleAccess> roles, bool sessionHasTwoFactor) =>
        sessionHasTwoFactor && roles.Any(r => BuiltInRoles.Is(r.Name, BuiltInRoles.Admin));

    public static bool RequiresTwoFactorFor(IEnumerable<RoleAccess> roles) => roles.Any(r => r.RequiresTwoFactor);
}
