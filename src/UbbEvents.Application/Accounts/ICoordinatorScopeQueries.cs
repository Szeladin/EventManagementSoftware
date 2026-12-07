namespace UbbEvents.Application.Accounts;

public interface ICoordinatorScopeQueries
{
    Task<IReadOnlyList<CoordinatorScopeItem>> ListAsync(string userId, CancellationToken ct = default);
}