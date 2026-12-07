using Microsoft.Extensions.Localization;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Components.Pages.Reservations.Manage;

internal static class PanelText
{
    public static string Places(IStringLocalizer<ScheduleResource> text, PanelTermRow term) => term.Capacity is int capacity
        ? text["Desk.Places", term.ReservedPlaces, capacity]
        : text["Desk.PlacesNoLimit", term.ReservedPlaces];

    public static string Places(IStringLocalizer<ScheduleResource> text, PanelPathRow path) => path.Mode == PathMode.Exclusive
        ? (path.ReservedPlaces > 0 ? text["Desk.Path.Taken", path.ReservedPlaces] : text["Desk.Path.Free"])
        : text["Desk.Places", path.ReservedPlaces, path.Capacity ?? 0];

    public static string Hours(PanelPathRow path, string prefix = "") =>
        path.StartTime is TimeOnly start && path.EndTime is TimeOnly end ? prefix + DateText.TimeRange(start, end) : "";
}