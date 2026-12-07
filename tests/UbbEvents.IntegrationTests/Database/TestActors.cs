using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.IntegrationTests.Database;

public static class TestActors
{
    public static readonly Actor Admin = new("test-admin", [BuiltInRoles.Admin, BuiltInRoles.User], HasTwoFactor: true);

    public static IDisposable AsAdmin(string? userId = null) => ActorContext.Use(userId is null ? Admin : Admin with { UserId = userId });

    public static IDisposable AsSystem() => ActorContext.UseSystem();
}
