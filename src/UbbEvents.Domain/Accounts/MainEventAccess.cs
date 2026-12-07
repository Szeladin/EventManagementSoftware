namespace UbbEvents.Domain.Accounts;

public sealed class MainEventAccess
{
    private readonly HashSet<int> mainEvents;

    private MainEventAccess(bool everywhere, bool inScope, HashSet<int> mainEvents)
    {
        Everywhere = everywhere;
        InScope = inScope;
        this.mainEvents = mainEvents;
    }

    public bool Everywhere { get; }
    public bool InScope { get; }
    public bool HasAny => Everywhere || InScope;
    public IReadOnlyCollection<int> ScopedMainEvents => InScope ? mainEvents : [];
    public static MainEventAccess From(
        IEnumerable<RoleAccess> roles, string permission, bool sessionHasTwoFactor, IEnumerable<CoordinatorScope> scopes)
    {
        var active = roles
            .Where(r => r.Permissions.Contains(permission) && (!r.RequiresTwoFactor || sessionHasTwoFactor))
            .ToList();
        return new MainEventAccess(
            active.Any(r => !r.IsScoped),
            active.Any(r => r.IsScoped),
            [.. scopes.Where(s => s.MainEventId is not null).Select(s => s.MainEventId!.Value)]);
    }

    public bool Covers(int mainEventId) => Everywhere || (InScope && mainEvents.Contains(mainEventId));
}