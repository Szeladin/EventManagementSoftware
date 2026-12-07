using UbbEvents.Application.Accounts;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Security;

public sealed class FakeActor(Actor? current = null) : ICurrentActor
{
    public Actor? Current { get; set; } = current;

    public bool IsSystem { get; init; }
}

public static class Access
{
    public const string RoomKeeper = "Opiekun sal";

    public static readonly Actor Admin = new("admin-id", [BuiltInRoles.Admin, BuiltInRoles.User], HasTwoFactor: true);

    public static readonly Actor AdminWithoutTwoFactor = Admin with { HasTwoFactor = false };

    public static readonly Actor Keeper = new("keeper-id", [RoomKeeper, BuiltInRoles.User], HasTwoFactor: false);

    public static readonly Actor User = new("user-id", [BuiltInRoles.User], HasTwoFactor: false);

    public static AccessGuard As(string userId) => Guard(new Actor(userId, [BuiltInRoles.User], HasTwoFactor: false));

    public static AccessGuard System => Guard(new FakeActor { IsSystem = true });

    public static AccessGuard Guard(Actor? actor) => Guard(new FakeActor(actor));

    private static AccessGuard Guard(FakeActor actor)
    {
        var roles = new FakeAccess();
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.Admin, requiresTwoFactor: true, isScoped: false, []));
        roles.Roles.Add(RoleAccess.Create(BuiltInRoles.User, requiresTwoFactor: false, isScoped: false, []));
        roles.Roles.Add(RoleAccess.Create(RoomKeeper, requiresTwoFactor: false, isScoped: false, [Permissions.ManageLocations]));
        return new AccessGuard(actor, roles);
    }
}
