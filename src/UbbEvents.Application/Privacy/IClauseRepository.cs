using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

public interface IClauseRepository
{
    Task<int> LastNumberAsync(CancellationToken ct = default);

    void Add(PrivacyClauseVersion version);
}
