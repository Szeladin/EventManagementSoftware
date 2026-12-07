using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

public interface IPathRepository
{
    Task<EducationPath?> FindAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<PathTerm>> TermsAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default);

    Task<bool> HadReservationsAsync(int pathId, CancellationToken ct = default);

    Task<ReservationKinds> ReservedKindsAsync(int pathId, CancellationToken ct = default);

    void Touch(EducationPath path);

    void Add(EducationPath path);

    void Remove(EducationPath path);
}