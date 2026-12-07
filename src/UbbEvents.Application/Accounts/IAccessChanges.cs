namespace UbbEvents.Application.Accounts;

public interface IAccessChanges
{
    event Action<string, bool>? UserChanged;

    event Action? RolesChanged;

    void NotifyUser(string userId, bool sessionEnded);

    void NotifyRoles();

    bool IsStale(string userId, DateTimeOffset sessionIssuedAt);
}