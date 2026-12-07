using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Domain.Offers;

public sealed partial class Offer
{
    public OfferRevision Revise(
        OfferContent content,
        ActivityType type,
        IReadOnlyList<OfferLeaderData> leaderData,
        IReadOnlyList<OfferEquipmentData> equipmentData,
        OfferChange? pending,
        string userId,
        DateTimeOffset now)
    {
        if (!AcceptsChangeRequests)
        {
            throw new DomainException(DomainErrors.OfferNotEditable);
        }

        if (type.Id != ActivityTypeId || content.ActivityTypeId != ActivityTypeId || content.MainEventId != MainEventId
            || content.UnitId != UnitId)
        {
            throw new DomainException(DomainErrors.OfferFieldLocked);
        }

        var proposed = Normalize(content, type, leaderData, equipmentData);
        var fields = ChangedFields(proposed);
        var outcome = (fields.Count > 0, pending) switch
        {
            (true, null) => OfferRevisionOutcome.ChangeRequested,
            (true, { } current) when !current.SameAs(proposed) => OfferRevisionOutcome.ChangeUpdated,
            (false, not null) => OfferRevisionOutcome.ChangeWithdrawn,
            _ => OfferRevisionOutcome.NoChanges,
        };
        switch (outcome)
        {
            case OfferRevisionOutcome.ChangeRequested or OfferRevisionOutcome.ChangeUpdated:
                UpdatedAt = now;
                AddHistory(OfferHistoryAction.ChangeRequested, userId, now, fields);
                break;
            case OfferRevisionOutcome.ChangeWithdrawn:
                WithdrawChange(userId, now);
                break;
        }

        return new OfferRevision(outcome, fields, fields.Count > 0 ? proposed : null);
    }

    public void WithdrawChange(string userId, DateTimeOffset now)
    {
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.ChangeWithdrawn, userId, now);
    }

    public IReadOnlyList<string> ApplyChange(OfferChange change, string? note, string userId, DateTimeOffset now, bool ownAllowed = false)
    {
        EnsureChangeReviewable(userId, ownAllowed);
        var justification = Text.Optional(note, NoteMaxLength);
        var fields = ChangedFields(change);

        Title = change.Title;
        Description = change.Description ?? Description;
        ScienceFieldId = change.ScienceFieldId ?? ScienceFieldId;
        TargetGroupId = change.TargetGroupId ?? TargetGroupId;
        DurationMinutes = change.DurationMinutes;
        Repetitions = change.Repetitions;
        MaxParticipants = change.MaxParticipants;
        PreferredLocationId = change.PreferredLocationId;
        MaterialsNote = change.MaterialsNote;
        ImageId = change.ImageId;
        ApplyLeaders(change.Leaders);
        ApplyEquipment(change.Equipment);
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.ChangeAccepted, userId, now, fields, justification);
        return fields;
    }

    public void RejectChange(string? note, string userId, DateTimeOffset now, bool ownAllowed = false)
    {
        EnsureChangeReviewable(userId, ownAllowed);
        var justification = Text.Optional(note, NoteMaxLength);
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.ChangeRejected, userId, now, note: justification);
    }

    public IReadOnlyList<string> ChangedFields(OfferChange change)
    {
        var fields = new List<string>();
        Track(fields, OfferFields.Title, Title, change.Title);
        Track(fields, OfferFields.Description, Description, change.Description ?? Description);
        Track(fields, OfferFields.ScienceFieldId, ScienceFieldId, change.ScienceFieldId ?? ScienceFieldId);
        Track(fields, OfferFields.TargetGroupId, TargetGroupId, change.TargetGroupId ?? TargetGroupId);
        Track(fields, OfferFields.DurationMinutes, DurationMinutes, change.DurationMinutes);
        Track(fields, OfferFields.Repetitions, Repetitions, change.Repetitions);
        Track(fields, OfferFields.MaxParticipants, MaxParticipants, change.MaxParticipants);
        Track(fields, OfferFields.PreferredLocationId, PreferredLocationId, change.PreferredLocationId);
        Track(fields, OfferFields.MaterialsNote, MaterialsNote, change.MaterialsNote);
        Track(fields, OfferFields.ImageId, ImageId, change.ImageId);
        if (!People(leaders.Select(l => (l.Email, l.FirstName, l.LastName)))
            .SequenceEqual(People(change.Leaders.Select(l => (l.Email, l.FirstName, l.LastName)))))
        {
            fields.Add(OfferFields.Leaders);
        }

        var current = equipment.OrderBy(e => e.EquipmentTypeId).Select(e => new OfferEquipmentData(e.EquipmentTypeId, e.Quantity));
        if (!current.SequenceEqual(change.Equipment.OrderBy(e => e.EquipmentTypeId)))
        {
            fields.Add(OfferFields.Equipment);
        }

        return fields;
    }

    private static OfferChange Normalize(
        OfferContent content, ActivityType type, IReadOnlyList<OfferLeaderData> leaderData,
        IReadOnlyList<OfferEquipmentData> equipmentData)
    {
        var title = Text.Required(content.Title, TitleMaxLength);
        var description = Text.Optional(content.Description, DescriptionMaxLength);
        var materialsNote = Text.Optional(content.MaterialsNote, MaterialsNoteMaxLength);
        var duration = type.HasSchedule ? content.DurationMinutes : null;
        var repetitions = type.HasSchedule ? content.Repetitions : null;
        var maxParticipants = type.HasParticipantLimit ? content.MaxParticipants : null;
        if (duration is < MinDurationMinutes or > MaxDurationMinutes
            || repetitions is < 1 or > MaxRepetitions
            || maxParticipants is < 1 or > MaxParticipantsLimit
            || equipmentData.Select(e => e.EquipmentTypeId).Distinct().Count() != equipmentData.Count)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        EnsureLeaders(leaderData);

        var incomplete = leaderData.Count == 0
            || description is null || content.ScienceFieldId is null || content.TargetGroupId is null
            || (type.HasSchedule && (duration is null || repetitions is null))
            || (type.HasParticipantLimit && maxParticipants is null);
        if (incomplete)
        {
            throw new DomainException(DomainErrors.OfferIncomplete);
        }

        var people = leaderData
            .Select(item => (item.Id, Leader: new OfferLeader(item)))
            .Select(p => new OfferLeaderData(p.Id, p.Leader.FirstName, p.Leader.LastName, p.Leader.Email))
            .ToList();
        var items = equipmentData
            .Select(item => new OfferEquipment(item.EquipmentTypeId, item.Quantity))
            .OrderBy(item => item.EquipmentTypeId)
            .Select(item => new OfferEquipmentData(item.EquipmentTypeId, item.Quantity))
            .ToList();
        return new OfferChange(
            title, duration, repetitions, maxParticipants, content.PreferredLocationId, materialsNote, people, items,
            content.ImageId, description, content.ScienceFieldId, content.TargetGroupId);
    }

    private static IEnumerable<(string Email, string FirstName, string LastName)> People(
        IEnumerable<(string Email, string FirstName, string LastName)> people) =>
        people.Select(p => p with { Email = p.Email.ToUpperInvariant() }).OrderBy(p => p.Email, StringComparer.Ordinal);

    private void EnsureChangeReviewable(string userId, bool ownAllowed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!AcceptsChangeRequests)
        {
            throw new DomainException(DomainErrors.OfferNotEditable);
        }

        if (userId == AuthorId && !ownAllowed)
        {
            throw new DomainException(DomainErrors.OwnOffer);
        }
    }
}