using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

public interface IPrivacyClauses
{
    Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default);
}