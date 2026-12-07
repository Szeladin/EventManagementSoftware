using UbbEvents.Application.Audit;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Web.Formatting;

public static class AuditText
{
    public static string? Value(AuditChange change, string? value) =>
        value is not null && change.Field == AuditEntities.RoleField ? BuiltInRoles.DisplayName(value, UiLanguage.IsEnglish) : value;

    public static string? Label(AuditItem item) =>
        item.EntityType == AuditEntities.Role && item.EntityLabel is { } role ? BuiltInRoles.DisplayName(role, UiLanguage.IsEnglish) : item.EntityLabel;
}
