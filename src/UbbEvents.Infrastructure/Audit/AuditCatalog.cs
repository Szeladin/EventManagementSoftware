using Microsoft.AspNetCore.Identity;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.Infrastructure.Audit;

public static class AuditCatalog
{
    private static readonly Dictionary<Type, AuditRule> IdentityRules = new()
    {
        [typeof(ApplicationRole)] = new(
            AuditEntities.Role, Ignored: [nameof(ApplicationRole.ConcurrencyStamp), nameof(ApplicationRole.NormalizedName)]),
        [typeof(RolePermission)] = new(AuditEntities.RolePermission),
        [typeof(ApplicationUser)] = new(
            AuditEntities.Account,
            Hidden:
            [
                nameof(ApplicationUser.Email), nameof(ApplicationUser.UserName), nameof(ApplicationUser.PhoneNumber),
                nameof(ApplicationUser.PasswordHash),
            ],
            Ignored:
            [
                nameof(ApplicationUser.ConcurrencyStamp), nameof(ApplicationUser.SecurityStamp),
                nameof(ApplicationUser.NormalizedUserName), nameof(ApplicationUser.NormalizedEmail),
                nameof(ApplicationUser.AccessFailedCount), nameof(ApplicationUser.LockoutEnabled),
                nameof(ApplicationUser.PhoneNumberConfirmed),
            ]),
        [typeof(IdentityUserRole<string>)] = new(
            AuditEntities.Account, IdProperty: nameof(IdentityUserRole<string>.UserId), Action: AuditAction.RoleChanged),
    };

    public static readonly IReadOnlyDictionary<Type, AuditRule> Rules =
        AuditPolicy.Rules.Concat(IdentityRules).ToDictionary(pair => pair.Key, pair => pair.Value);

    public static AuditRule? Find(Type type) => Rules.GetValueOrDefault(type);
}