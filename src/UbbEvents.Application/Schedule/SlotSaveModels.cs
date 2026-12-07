using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public sealed record SlotInput(
    DateOnly Date, TimeOnly StartTime, TimeOnly? EndTime, int LocationId, int? Capacity,
    ReservationKinds AllowedKinds = ReservationKinds.All, string? Version = null);

public sealed record SlotSaveOptions(bool AcceptCapacityWarning = false, bool ConfirmMove = false, string? Message = null);

public sealed record PathWithTerms(EducationPath Path, IReadOnlyList<PathTerm> Terms);

public sealed record SlotConflictItem(
    SlotConflictKind Kind, string OfferTitle, TimeOnly StartTime, TimeOnly EndTime, string LocationName, string? LeaderName);

public sealed record SlotSaveResult(string? Error, IReadOnlyList<SlotConflictItem> Conflicts, int? RoomCapacity, int Affected = 0, int AffectedPlaces = 0)
{
    public static readonly SlotSaveResult Success = new(null, [], null);

    public bool Succeeded => Error is null;

    public static SlotSaveResult Fail(string error) => new(error, [], null);
}

public sealed record SlotPlace(int Id, int? EditionId, bool IsActive, bool BuildingActive, int? Capacity)
{
    public bool AvailableIn(int editionId, int? currentLocationId) =>
        Id == currentLocationId || (IsActive && (EditionId == editionId || (EditionId is null && BuildingActive)));
}