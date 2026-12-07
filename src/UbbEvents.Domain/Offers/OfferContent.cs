namespace UbbEvents.Domain.Offers;

public sealed record OfferContent(
    int MainEventId,
    int? ActivityTypeId,
    int? UnitId,
    int? ScienceFieldId,
    int? TargetGroupId,
    string Title,
    string? Description,
    int? DurationMinutes,
    int? Repetitions,
    int? MaxParticipants,
    int? PreferredLocationId,
    string? MaterialsNote,
    Guid? ImageId = null);

public sealed record OfferLeaderData(int? Id, string FirstName, string LastName, string Email);

public sealed record OfferEquipmentData(int EquipmentTypeId, int Quantity);