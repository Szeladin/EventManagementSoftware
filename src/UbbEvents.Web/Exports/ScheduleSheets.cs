using System.Globalization;
using Microsoft.Extensions.Localization;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Exports;

public static class ScheduleSheets
{
    public static Workbook Build(IReadOnlyList<ScheduleExportRow> rows, IStringLocalizer<ScheduleResource> text)
    {
        Column[] columns =
        [
            new(text["Export.MainEvent"], 22), new(text["Export.Date"], 12), new(text["Export.Start"], 8), new(text["Export.End"], 8),
            new(text["Export.Building"], 24), new(text["Export.Room"], 24), new(text["Export.OfferId"], 10), new(text["Export.Title"], 40),
            new(text["Export.Unit"], 28), new(text["Export.Capacity"], 10), new(text["Export.Reserved"], 10), new(text["Export.Free"], 10),
            new(text["Export.Kinds"], 30), new(text["Export.Status"], 14), new(text["Export.Paths"], 40),
        ];
        var cells = rows.Select(r => (IReadOnlyList<Cell>)
        [
            Cell.Of(UiLanguage.Pick(r.MainEventNamePl, r.MainEventNameEn)), Cell.Of(r.Date), Cell.Of(Time(r.StartTime)), Cell.Of(Time(r.EndTime)),
            Cell.Of(r.BuildingName), Cell.Of(r.LocationName), Cell.Of(r.OfferId), Cell.Of(r.Title),
            Cell.Of(r.UnitNamePl is null ? null : UiLanguage.Pick(r.UnitNamePl, r.UnitNameEn)),
            Cell.Of(r.Capacity), Cell.Of(r.ReservedPlaces), Cell.Of(r.FreePlaces),
            Cell.Of(Kinds(r.AllowedKinds, text)), Cell.Of(text[$"Export.Status.{r.Status}"].Value),
            Cell.Of(string.Join(", ", r.Paths.Select(p => UiLanguage.Pick(p.NamePl, p.NameEn)))),
        ]).ToList();

        return new Workbook([new Sheet(text["Export.Sheet"], columns, cells)]);
    }

    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Kinds(ReservationKinds kinds, IStringLocalizer<ScheduleResource> text)
    {
        var names = new List<string>();
        if (kinds.HasFlag(ReservationKinds.Private))
        {
            names.Add(text["Plan.Kind.Private"]);
        }

        if (kinds.HasFlag(ReservationKinds.Group))
        {
            names.Add(text["Plan.Kind.Group"]);
        }

        return names.Count == 0 ? text["Export.Kinds.None"] : string.Join(", ", names);
    }
}