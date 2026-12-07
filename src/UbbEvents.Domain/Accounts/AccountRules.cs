using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Accounts;

public static class AccountRules
{
    public static bool IsFixedRole(string role, bool actingOnSelf) =>
        BuiltInRoles.Is(role, BuiltInRoles.User) || (actingOnSelf && BuiltInRoles.Is(role, BuiltInRoles.Admin));

    public static IReadOnlyList<string> PlanRoles(
        bool actingOnSelf,
        IReadOnlyCollection<string> current,
        IReadOnlyCollection<string> requested,
        bool anotherActiveAdminExists)
    {
        var losesAdmin = Has(current, BuiltInRoles.Admin) && !Has(requested, BuiltInRoles.Admin);
        if (losesAdmin && IsFixedRole(BuiltInRoles.Admin, actingOnSelf))
        {
            throw new DomainException(DomainErrors.CannotRemoveOwnAdminRole);
        }

        if (losesAdmin && !anotherActiveAdminExists)
        {
            throw new DomainException(DomainErrors.LastAdministrator);
        }

        return [.. requested.Append(BuiltInRoles.User).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public static void EnsureCanDeleteOwnAccount(bool isAdmin, bool anotherActiveAdminExists)
    {
        if (isAdmin && !anotherActiveAdminExists)
        {
            throw new DomainException(DomainErrors.LastAdministrator);
        }
    }

    private static bool Has(IEnumerable<string> roles, string role) => roles.Contains(role, StringComparer.OrdinalIgnoreCase);
}