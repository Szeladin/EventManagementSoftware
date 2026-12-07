using System.Globalization;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Audit;
using UbbEvents.Web.Formatting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class AuditTextTests
{
    private static AuditItem Item(string entityType, string? label) =>
        new(1, DateTimeOffset.UnixEpoch, null, null, AuditAction.RoleChanged, entityType, "id", label, []);

    [Theory]
    [InlineData("pl", "Koordynator", "Użytkownik")]
    [InlineData("en", "Coordinator", "User")]
    public void BuiltInRolesAreShownByTheirNames(string culture, string coordinator, string user)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var role = new AuditChange(AuditEntities.RoleField, "Coordinator", "User");
            var other = new AuditChange("Name", "Coordinator");

            Assert.Equal((coordinator, user), (AuditText.Value(role, role.Before), AuditText.Value(role, role.After)));
            Assert.Equal("Opiekun", AuditText.Value(role, "Opiekun"));
            Assert.Null(AuditText.Value(role, null));
            Assert.Equal("Coordinator", AuditText.Value(other, other.Before));
            Assert.Equal(coordinator, AuditText.Label(Item(AuditEntities.Role, "Coordinator")));
            Assert.Equal("Coordinator", AuditText.Label(Item(AuditEntities.Account, "Coordinator")));
            Assert.Null(AuditText.Label(Item(AuditEntities.Role, null)));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
