using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Accounts;

public interface IRoleAccessProvider
{
    ValueTask<IReadOnlyList<RoleAccess>> GetAsync(IEnumerable<string> roleNames, CancellationToken ct = default);

    void Invalidate();
}