using UbbEvents.Application.Paths;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Web.Components.Pages.Schedule.Paths;

public sealed class PathFormModel
{
    public string? NamePl { get; set; }

    public string? NameEn { get; set; }

    public string? DescriptionPl { get; set; }

    public string? DescriptionEn { get; set; }

    public DateOnly Date { get; set; }

    public string? MeetingPoint { get; set; }

    public TimeOnly? MeetingTime { get; set; }

    public PathMode Mode { get; set; } = PathMode.Exclusive;

    public int? Capacity { get; set; }

    public bool AllowGroups { get; set; } = true;

    public bool AllowPrivate { get; set; }

    public HashSet<int> Slots { get; } = [];

    public ReservationKinds Kinds =>
        (AllowGroups ? ReservationKinds.Group : ReservationKinds.None) | (AllowPrivate ? ReservationKinds.Private : ReservationKinds.None);

    public static PathFormModel From(PathEditor editor)
    {
        var details = editor.Details;
        var model = new PathFormModel
        {
            NamePl = details.NamePl,
            NameEn = details.NameEn,
            DescriptionPl = details.DescriptionPl,
            DescriptionEn = details.DescriptionEn,
            Date = details.Date,
            MeetingPoint = details.MeetingPoint,
            MeetingTime = details.MeetingTime,
            Mode = details.Mode,
            Capacity = details.Capacity,
            AllowGroups = details.AllowedKinds.HasFlag(ReservationKinds.Group),
            AllowPrivate = details.AllowedKinds.HasFlag(ReservationKinds.Private),
        };
        model.Slots.UnionWith(editor.Terms.Select(t => t.SlotId));
        return model;
    }

    public PathDetails ToDetails() => new(
        NamePl ?? "", NameEn, DescriptionPl, DescriptionEn, Date, MeetingPoint, MeetingTime, Mode,
        Mode == PathMode.Limited ? Capacity : null, Kinds);
}