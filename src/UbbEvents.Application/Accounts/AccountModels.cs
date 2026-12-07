namespace UbbEvents.Application.Accounts;

public sealed record AccountQuery(string? Search, string? Role, int Skip, int Take);

public sealed record AccountListItem(
    string Id,
    string FirstName,
    string LastName,
    string Email,
    bool EmailConfirmed,
    bool IsBlocked,
    bool TwoFactorEnabled,
    IReadOnlyList<string> Roles);

public sealed record AccountPage(IReadOnlyList<AccountListItem> Items, int Total);

public sealed record RoleItem(
    string Id,
    string Name,
    string? Description,
    bool IsBuiltIn,
    bool IsLocked,
    bool RequiresTwoFactor,
    bool IsScoped,
    IReadOnlyList<string> Permissions,
    int UserCount,
    string? Version = null);