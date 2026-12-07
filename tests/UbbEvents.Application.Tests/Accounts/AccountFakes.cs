using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class FakeDirectory : IAccountDirectory
{
    public Dictionary<string, AccountListItem> Accounts { get; } = [];

    public List<RoleItem> Roles { get; } =
    [
        Role("admin-id", BuiltInRoles.Admin, userCount: 1),
        Role("coord-id", BuiltInRoles.Coordinator),
        Role("user-id", BuiltInRoles.User),
        Role("custom-id", "Opiekun sal", userCount: 2),
    ];

    public bool AdminLockHeld { get; private set; }

    public int AdminLocks { get; private set; }

    public bool CheckedUnderLock { get; private set; }

    public bool SavedUnderLock { get; private set; }

    public IReadOnlyCollection<string>? SavedRoles { get; private set; }

    public RoleDefinition? SavedRole { get; private set; }

    public string? SavedVersion { get; private set; }

    public string? DeletedRole { get; private set; }

    public static RoleItem Role(string id, string name, int userCount = 0) =>
        new(id, name, null, BuiltInRoles.IsBuiltIn(name), BuiltInRoles.IsLocked(name), true, false, [], userCount);

    public AccountListItem Add(string id, params string[] roles)
    {
        var account = new AccountListItem(id, "Jan", "Nowak", $"{id}@test.local", true, false, true, roles);
        Accounts[id] = account;
        return account;
    }

    public Task<AccountPage> ListAsync(AccountQuery query, CancellationToken ct = default) =>
        Task.FromResult(new AccountPage([.. Accounts.Values], Accounts.Count));

    public Task<AccountListItem?> GetAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.GetValueOrDefault(userId));

    public Task<PersonalData?> PersonalDataAsync(string userId, CancellationToken ct = default) =>
        Task.FromResult(Accounts.TryGetValue(userId, out var a)
            ? new PersonalData(new Dictionary<string, string> { ["Email"] = a.Email }, [], [], [], [])
            : null);

    public Task<IReadOnlyList<RoleItem>> ListRolesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<RoleItem>>(Roles);

    public Task<RoleItem?> GetRoleAsync(string roleId, CancellationToken ct = default) =>
        Task.FromResult(Roles.Find(r => r.Id == roleId));

    public Task<bool> AnotherActiveAdminExistsAsync(string exceptUserId, CancellationToken ct = default)
    {
        CheckedUnderLock = AdminLockHeld;
        return Task.FromResult(Accounts.Values.Any(a =>
            a.Id != exceptUserId && !a.IsBlocked && a.Roles.Any(role => BuiltInRoles.Is(role, BuiltInRoles.Admin))));
    }

    public Task<IAsyncDisposable> LockAdminChangesAsync(CancellationToken ct = default)
    {
        Assert.False(AdminLockHeld);
        AdminLockHeld = true;
        AdminLocks++;
        return Task.FromResult<IAsyncDisposable>(new Release(this));
    }

    private sealed class Release(FakeDirectory directory) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            directory.AdminLockHeld = false;
            return ValueTask.CompletedTask;
        }
    }

    public Task<bool> RoleNameTakenAsync(string name, string? exceptRoleId, CancellationToken ct = default) =>
        Task.FromResult(Roles.Exists(r => BuiltInRoles.Is(r.Name, name) && r.Id != exceptRoleId));

    public Task<IReadOnlyList<string>> RoleHoldersAsync(string roleId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<string>>(["holder-1", "holder-2"]);

    public Task<Result> SetRolesAsync(string userId, IReadOnlyCollection<string> roleNames, CancellationToken ct = default)
    {
        SavedRoles = roleNames;
        SavedUnderLock = AdminLockHeld;
        return Task.FromResult(Result.Success);
    }

    public Task<Result<string>> SaveRoleAsync(string? roleId, RoleDefinition role, string? version, CancellationToken ct = default)
    {
        SavedRole = role;
        SavedVersion = version;
        return Task.FromResult(Result.Ok(roleId ?? "new-id"));
    }

    public Task<Result> DeleteRoleAsync(string roleId, CancellationToken ct = default)
    {
        DeletedRole = roleId;
        return Task.FromResult(Result.Success);
    }
}

public sealed class FakeChanges : IAccessChanges
{
    public List<(string UserId, bool SessionEnded)> Users { get; } = [];

    public int RoleChanges { get; private set; }

    public event Action<string, bool>? UserChanged;

    public event Action? RolesChanged;

    public void NotifyUser(string userId, bool sessionEnded)
    {
        Users.Add((userId, sessionEnded));
        UserChanged?.Invoke(userId, sessionEnded);
    }

    public void NotifyRoles()
    {
        RoleChanges++;
        RolesChanged?.Invoke();
    }

    public bool IsStale(string userId, DateTimeOffset sessionIssuedAt) => false;
}

public sealed class FakeAccess : IRoleAccessProvider
{
    public List<RoleAccess> Roles { get; } = [];

    public int Invalidations { get; private set; }

    public ValueTask<IReadOnlyList<RoleAccess>> GetAsync(IEnumerable<string> roleNames, CancellationToken ct = default) =>
        ValueTask.FromResult<IReadOnlyList<RoleAccess>>([.. Roles.Where(r => roleNames.Any(name => BuiltInRoles.Is(name, r.Name)))]);

    public void Invalidate() => Invalidations++;
}