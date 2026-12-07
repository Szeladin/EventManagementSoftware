namespace UbbEvents.Application.Accounts;

public sealed record CoordinatorScopeItem(
    int Id, int EditionId, string EditionPl, string? EditionEn, bool IsUnit, string TargetPl, string? TargetEn);

public sealed record CoordinatorScopeInput(string UserId, int EditionId, int? MainEventId, int? UnitId);