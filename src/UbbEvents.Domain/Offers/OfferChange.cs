namespace UbbEvents.Domain.Offers;

public sealed record OfferChange(
    string Title,
    int? DurationMinutes,
    int? Repetitions,
    int? MaxParticipants,
    int? PreferredLocationId,
    string? MaterialsNote,
    IReadOnlyList<OfferLeaderData> Leaders,
    IReadOnlyList<OfferEquipmentData> Equipment,
    Guid? ImageId = null,
    string? Description = null,
    int? ScienceFieldId = null,
    int? TargetGroupId = null)
{
    public bool SameAs(OfferChange other) =>
        Title == other.Title
        && DurationMinutes == other.DurationMinutes
        && Repetitions == other.Repetitions
        && MaxParticipants == other.MaxParticipants
        && PreferredLocationId == other.PreferredLocationId
        && MaterialsNote == other.MaterialsNote
        && ImageId == other.ImageId
        && (Description is null || Description == other.Description)
        && (ScienceFieldId is null || ScienceFieldId == other.ScienceFieldId)
        && (TargetGroupId is null || TargetGroupId == other.TargetGroupId)
        && Leaders.SequenceEqual(other.Leaders)
        && Equipment.OrderBy(e => e.EquipmentTypeId).SequenceEqual(other.Equipment.OrderBy(e => e.EquipmentTypeId));
}

public enum OfferRevisionOutcome
{
    NoChanges = 0,
    ChangeRequested = 2,
    ChangeUpdated = 3,
    ChangeWithdrawn = 4,
}
public sealed record OfferRevision(
    OfferRevisionOutcome Outcome, IReadOnlyList<string> ProposedFields, OfferChange? Proposed);