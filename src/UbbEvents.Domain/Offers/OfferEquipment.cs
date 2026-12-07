using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Offers;

public sealed class OfferEquipment
{
    public const int MaxQuantity = 99;

    private OfferEquipment()
    {
    }

    internal OfferEquipment(int equipmentTypeId, int quantity)
    {
        EquipmentTypeId = equipmentTypeId;
        SetQuantity(quantity);
    }

    public int OfferId { get; private set; }
    public int EquipmentTypeId { get; private set; }
    public int Quantity { get; private set; }

    internal bool SetQuantity(int quantity)
    {
        if (quantity is < 1 or > MaxQuantity)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        var changed = quantity != Quantity;
        Quantity = quantity;
        return changed;
    }
}