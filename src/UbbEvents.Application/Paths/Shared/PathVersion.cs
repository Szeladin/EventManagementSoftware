using System.Text.Json;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Paths;

public static class PathVersion
{
    public static string Of(EducationPath path) => JsonSerializer.Serialize(new
    {
        path.NamePl,
        path.NameEn,
        path.DescriptionPl,
        path.DescriptionEn,
        path.Date,
        path.MeetingPoint,
        path.MeetingTime,
        path.Mode,
        path.Capacity,
        path.AllowedKinds,
        path.IsPublished,
        path.Status,
        Slots = path.Slots.Select(s => s.SlotId).Order(),
    });
}
