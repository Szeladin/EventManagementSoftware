using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public interface IAccountDirectory
{
    Task<AccountPage> ListAsync(AccountQuery query, CancellationToken ct = default);

    Task<AccountListItem?> GetAsync(string userId, CancellationToken ct = default);

    Task<PersonalData?> PersonalDataAsync(string userId, CancellationToken ct = default);

    Task<IReadOnlyList<RoleItem>> ListRolesAsync(CancellationToken ct = default);

    Task<RoleItem?> GetRoleAsync(string roleId, CancellationToken ct = default);

    Task<bool> AnotherActiveAdminExistsAsync(string exceptUserId, CancellationToken ct = default);

    Task<IAsyncDisposable> LockAdminChangesAsync(CancellationToken ct = default);

    Task<bool> RoleNameTakenAsync(string name, string? exceptRoleId, CancellationToken ct = default);

    Task<IReadOnlyList<string>> RoleHoldersAsync(string roleId, CancellationToken ct = default);

    Task<Result> SetRolesAsync(string userId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default);

    Task<Result<string>> SaveRoleAsync(string? roleId, RoleDefinition role, string? version, CancellationToken ct = default);

    Task<Result> DeleteRoleAsync(string roleId, CancellationToken ct = default);
}