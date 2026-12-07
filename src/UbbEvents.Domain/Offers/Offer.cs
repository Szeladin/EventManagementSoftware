using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Domain.Offers;

public sealed partial class Offer
{
    public const int TitleMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int MaterialsNoteMaxLength = 2000;
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 600;
    public const int MaxRepetitions = 50;
    public const int MaxParticipantsLimit = 5000;
    public const int MaxLeaders = 10;
    public const int NoteMaxLength = 1000;

    private readonly List<OfferLeader> leaders = [];
    private readonly List<OfferEquipment> equipment = [];
    private readonly List<OfferHistoryEntry> history = [];
    private readonly List<OfferComment> comments = [];

    private Offer()
    {
    }

    public int Id { get; private set; }
    public int MainEventId { get; private set; }
    public string? AuthorId { get; private set; }
    public int? ActivityTypeId { get; private set; }
    public int? UnitId { get; private set; }
    public int? ScienceFieldId { get; private set; }
    public int? TargetGroupId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public int? DurationMinutes { get; private set; }
    public int? Repetitions { get; private set; }
    public int? MaxParticipants { get; private set; }
    public int? PreferredLocationId { get; private set; }
    public string? MaterialsNote { get; private set; }
    public Guid? ImageId { get; private set; }
    public OfferStatus Status { get; private set; }
    public OfferRecommendation Recommendation { get; private set; }
    public string? RecommendedById { get; private set; }
    public string? RecommendationNote { get; private set; }
    public DateTimeOffset? RecommendedAt { get; private set; }
    public bool ChangedAfterRecommendation { get; private set; }
    public string? DecidedById { get; private set; }
    public string? DecisionNote { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }

    public IReadOnlyCollection<OfferLeader> Leaders => leaders;
    public IReadOnlyCollection<OfferEquipment> Equipment => equipment;
    public IReadOnlyCollection<OfferHistoryEntry> History => history;
    public IReadOnlyCollection<OfferComment> Comments => comments;

    public bool IsEditable => Status is OfferStatus.Draft or OfferStatus.Submitted or OfferStatus.ReturnedForCorrection;
    public bool CanSubmit => Status is OfferStatus.Draft or OfferStatus.ReturnedForCorrection;
    public bool CanWithdraw => Status is not (OfferStatus.Rejected or OfferStatus.Completed or OfferStatus.Cancelled);
    public bool AcceptsComments => Status != OfferStatus.Draft;
    public bool IsPlannable => Status is OfferStatus.Accepted or OfferStatus.Scheduled;

    public bool AcceptsChangeRequests => IsPlannable;
    public int RequiredSlots => Repetitions ?? 1;

    public static Offer Create(
        string authorId,
        OfferContent content,
        ActivityType? type,
        IReadOnlyList<OfferLeaderData> leaders,
        IReadOnlyList<OfferEquipmentData> equipment,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authorId);

        var offer = new Offer { AuthorId = authorId, Status = OfferStatus.Draft, CreatedAt = now, UpdatedAt = now };
        offer.Apply(content, type, leaders, equipment);
        offer.AddHistory(OfferHistoryAction.Created, authorId, now);
        return offer;
    }

    public void Update(
        OfferContent content,
        ActivityType? type,
        IReadOnlyList<OfferLeaderData> leaders,
        IReadOnlyList<OfferEquipmentData> equipment,
        string userId,
        DateTimeOffset now)
    {
        if (!IsEditable)
        {
            throw new DomainException(DomainErrors.OfferNotEditable);
        }

        var changed = Apply(content, type, leaders, equipment);
        UpdatedAt = now;
        if (Status == OfferStatus.Draft)
        {
            return;
        }

        EnsureComplete(type);
        if (changed.Count > 0)
        {
            ChangedAfterRecommendation = Recommendation != OfferRecommendation.None;
            AddHistory(OfferHistoryAction.Updated, userId, now, changed);
        }
    }

    public void Submit(ActivityType? type, string userId, DateTimeOffset now)
    {
        if (!CanSubmit)
        {
            throw new DomainException(DomainErrors.OfferNotEditable);
        }

        EnsureComplete(type);
        if (Status == OfferStatus.ReturnedForCorrection)
        {
            DecidedById = null;
            DecisionNote = null;
            DecidedAt = null;
            ChangedAfterRecommendation = Recommendation != OfferRecommendation.None;
        }

        Status = OfferStatus.Submitted;
        SubmittedAt = now;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.Submitted, userId, now);
    }

    public OfferComment AddComment(string userId, string? content, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        if (!AcceptsComments)
        {
            throw new DomainException(DomainErrors.CommentsUnavailable);
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            throw new DomainException(DomainErrors.CommentRequired);
        }

        var comment = new OfferComment(userId, Text.Required(content, OfferComment.ContentMaxLength), now);
        comments.Add(comment);
        return comment;
    }

    public void Cancel(string userId, DateTimeOffset now)
    {
        if (Status == OfferStatus.Draft || !CanWithdraw)
        {
            throw new DomainException(DomainErrors.OfferNotCancellable);
        }

        Status = OfferStatus.Cancelled;
        UpdatedAt = now;
        AddHistory(OfferHistoryAction.Cancelled, userId, now);
    }

    private List<string> Apply(
        OfferContent content,
        ActivityType? type,
        IReadOnlyList<OfferLeaderData> leaderData,
        IReadOnlyList<OfferEquipmentData> equipmentData)
    {
        if (type?.Id != content.ActivityTypeId)
        {
            throw new ArgumentException("Typ zajęć nie odpowiada treści oferty.", nameof(type));
        }

        var title = Text.Required(content.Title, TitleMaxLength);
        var description = Text.Optional(content.Description, DescriptionMaxLength);
        var materialsNote = Text.Optional(content.MaterialsNote, MaterialsNoteMaxLength);
        var duration = type is { HasSchedule: false } ? null : content.DurationMinutes;
        var repetitions = type is { HasSchedule: false } ? null : content.Repetitions;
        var maxParticipants = type is { HasParticipantLimit: false } ? null : content.MaxParticipants;

        if (duration is < MinDurationMinutes or > MaxDurationMinutes
            || repetitions is < 1 or > MaxRepetitions
            || maxParticipants is < 1 or > MaxParticipantsLimit)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        var changed = new List<string>();
        Track(changed, nameof(MainEventId), MainEventId, content.MainEventId);
        Track(changed, nameof(ActivityTypeId), ActivityTypeId, content.ActivityTypeId);
        Track(changed, nameof(UnitId), UnitId, content.UnitId);
        Track(changed, nameof(ScienceFieldId), ScienceFieldId, content.ScienceFieldId);
        Track(changed, nameof(TargetGroupId), TargetGroupId, content.TargetGroupId);
        Track(changed, nameof(Title), Title, title);
        Track(changed, nameof(Description), Description, description);
        Track(changed, nameof(DurationMinutes), DurationMinutes, duration);
        Track(changed, nameof(Repetitions), Repetitions, repetitions);
        Track(changed, nameof(MaxParticipants), MaxParticipants, maxParticipants);
        Track(changed, nameof(PreferredLocationId), PreferredLocationId, content.PreferredLocationId);
        Track(changed, nameof(MaterialsNote), MaterialsNote, materialsNote);
        Track(changed, nameof(ImageId), ImageId, content.ImageId);

        var leadersChanged = ApplyLeaders(leaderData);
        var equipmentChanged = ApplyEquipment(equipmentData);

        MainEventId = content.MainEventId;
        ActivityTypeId = content.ActivityTypeId;
        UnitId = content.UnitId;
        ScienceFieldId = content.ScienceFieldId;
        TargetGroupId = content.TargetGroupId;
        Title = title;
        Description = description;
        DurationMinutes = duration;
        Repetitions = repetitions;
        MaxParticipants = maxParticipants;
        PreferredLocationId = content.PreferredLocationId;
        MaterialsNote = materialsNote;
        ImageId = content.ImageId;

        if (leadersChanged)
        {
            changed.Add(nameof(Leaders));
        }

        if (equipmentChanged)
        {
            changed.Add(nameof(Equipment));
        }

        return changed;
    }

    private static void EnsureLeaders(IReadOnlyList<OfferLeaderData> data)
    {
        if (data.Count > MaxLeaders)
        {
            throw new DomainException(DomainErrors.TooManyLeaders);
        }

        if (data.DistinctBy(l => l.Email?.Trim(), StringComparer.OrdinalIgnoreCase).Count() != data.Count)
        {
            throw new DomainException(DomainErrors.LeaderEmailDuplicate);
        }
    }

    private bool ApplyLeaders(IReadOnlyList<OfferLeaderData> data)
    {
        EnsureLeaders(data);
        var changed = false;
        var kept = new List<OfferLeader>();
        foreach (var item in data)
        {
            var leader = item.Id is int id ? leaders.FirstOrDefault(l => l.Id == id && !kept.Contains(l)) : null;
            if (leader is null)
            {
                leader = new OfferLeader(item);
                leaders.Add(leader);
                changed = true;
            }
            else
            {
                changed |= leader.Change(item);
            }

            kept.Add(leader);
        }

        return leaders.RemoveAll(l => !kept.Contains(l)) > 0 || changed;
    }

    private bool ApplyEquipment(IReadOnlyList<OfferEquipmentData> data)
    {
        if (data.Select(e => e.EquipmentTypeId).Distinct().Count() != data.Count)
        {
            throw new DomainException(DomainErrors.ValueOutOfRange);
        }

        var changed = false;
        foreach (var item in data)
        {
            var existing = equipment.FirstOrDefault(e => e.EquipmentTypeId == item.EquipmentTypeId);
            if (existing is null)
            {
                equipment.Add(new OfferEquipment(item.EquipmentTypeId, item.Quantity));
                changed = true;
            }
            else
            {
                changed |= existing.SetQuantity(item.Quantity);
            }
        }

        return equipment.RemoveAll(e => data.All(d => d.EquipmentTypeId != e.EquipmentTypeId)) > 0 || changed;
    }

    private void EnsureComplete(ActivityType? type)
    {
        var complete = type is not null
            && ScienceFieldId is not null
            && TargetGroupId is not null
            && Description is not null
            && leaders.Count > 0
            && (!type.HasSchedule || (DurationMinutes is not null && Repetitions is not null))
            && (!type.HasParticipantLimit || MaxParticipants is not null);

        if (!complete)
        {
            throw new DomainException(DomainErrors.OfferIncomplete);
        }
    }

    private void AddHistory(
        OfferHistoryAction action, string? userId, DateTimeOffset at, IReadOnlyList<string>? changedFields = null, string? note = null) =>
        history.Add(new OfferHistoryEntry(action, userId, at, changedFields, note));

    private static void Track<T>(List<string> changed, string field, T before, T after)
    {
        if (!EqualityComparer<T>.Default.Equals(before, after))
        {
            changed.Add(field);
        }
    }
}