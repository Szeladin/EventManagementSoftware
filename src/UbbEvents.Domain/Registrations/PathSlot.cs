namespace UbbEvents.Domain.Registrations;

public sealed class PathSlot
{
    private PathSlot()
    {
    }

    internal PathSlot(int slotId) => SlotId = slotId;

    public int PathId { get; private set; }
    public int SlotId { get; private set; }
}