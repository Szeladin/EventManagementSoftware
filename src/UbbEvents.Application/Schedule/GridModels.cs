namespace UbbEvents.Application.Schedule;

public sealed record GridRow(
    int SlotId,
    int OfferId,
    int MainEventId,
    string Title,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int? Capacity,
    int LocationId,
    string LocationName,
    string? BuildingName,
    int? RoomCapacity);

public sealed record GridSlot(
    int SlotId,
    int? OfferId,
    int MainEventId,
    string? Title,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int? Capacity,
    bool ExceedsRoom)
{
    public bool CanOpen => OfferId is not null;
}

public sealed record GridRoom(int LocationId, string Name, string? BuildingName, int? Capacity, IReadOnlyList<GridSlot> Slots);

public sealed record ScheduleGrid(DateOnly Date, IReadOnlyList<GridRoom> Rooms);