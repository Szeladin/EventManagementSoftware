using System.Globalization;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Web.Formatting;

public static class ProgramText
{
    public static string Place(ProgramTerm term) => PlaceText.Of(term.LocationName, term.BuildingName);

    public static string Taken(ProgramTerm term) => term.Capacity is int limit and > 0
        ? (100 * (limit - term.FreePlaces) / limit).ToString(CultureInfo.InvariantCulture)
        : "0";

    public static string Status(ProgramTerm term) =>
        term.IsCancelled ? "cancelled"
        : term.OnlyInPath ? "path"
        : !term.AcceptsReservations ? "open"
        : term.FreePlaces == 0 ? "full"
        : term.FreePlaces * 4 < term.Capacity ? "few"
        : "ok";

    public static string? OnlyKind(ProgramTerm term) => !term.AcceptsReservations ? null : term.AllowedKinds switch
    {
        ReservationKinds.Group => "Program.OnlyGroups",
        ReservationKinds.Private => "Program.OnlyPrivate",
        _ => null,
    };
}