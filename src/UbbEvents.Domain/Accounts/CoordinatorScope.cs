namespace UbbEvents.Domain.Accounts;

public sealed class CoordinatorScope
{
    private CoordinatorScope()
    {
    }

    public int Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public int? EditionId { get; private set; }
    public int? MainEventId { get; private set; }
    public int? UnitId { get; private set; }

    public static CoordinatorScope ForMainEvent(string userId, int mainEventId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new CoordinatorScope { UserId = userId, MainEventId = mainEventId };
    }

    public static CoordinatorScope ForUnit(string userId, int editionId, int unitId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new CoordinatorScope { UserId = userId, EditionId = editionId, UnitId = unitId };
    }
}