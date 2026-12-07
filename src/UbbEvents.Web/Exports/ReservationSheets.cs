using System.Globalization;
using Microsoft.Extensions.Localization;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Reservations;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Exports;

public static class ReservationSheets
{
    public static Workbook ForEvent(ReservationExport export, IStringLocalizer<ScheduleResource> text, TimeZoneInfo zone)
    {
        Column[] termColumns =
        [
            new(text["Export.Title"], 36), new(text["Export.Date"], 12), new(text["Export.Start"], 8), new(text["Export.End"], 8),
            new(text["Export.Place"], 28), new(text["Export.TermState"], 14), .. PersonColumns(text),
        ];
        var terms = export.Terms.SelectMany(t => t.Reservations.Select(r => (IReadOnlyList<Cell>)
        [
            Cell.Of(t.Term.Title), Cell.Of(t.Term.Date), Cell.Of(Time(t.Term.StartTime)), Cell.Of(Time(t.Term.EndTime)),
            Cell.Of(t.Term.Place), Cell.Of(text[t.Term.IsCancelled ? "Export.Status.Cancelled" : "Export.Status.Active"].Value),
            .. Person(r, text, zone),
        ])).ToList();

        Column[] pathColumns =
        [
            new(text["Export.Path"], 36), new(text["Export.Date"], 12), new(text["Export.Start"], 8), new(text["Export.End"], 8),
            .. PersonColumns(text),
        ];
        var paths = export.Paths.SelectMany(p => p.Reservations.Select(r => (IReadOnlyList<Cell>)
        [
            Cell.Of(UiLanguage.Pick(p.Path.NamePl, p.Path.NameEn)), Cell.Of(p.Path.Date), Cell.Of(Time(p.Path.StartTime)),
            Cell.Of(Time(p.Path.EndTime)), .. Person(r, text, zone),
        ])).ToList();

        return new Workbook([new Sheet(text["Export.TermsSheet"], termColumns, terms), new Sheet(text["Export.Paths"], pathColumns, paths)]);
    }

    public static Workbook ForTarget(ReservationExport export, IStringLocalizer<ScheduleResource> text, TimeZoneInfo zone)
    {
        var rows = export.Terms.SelectMany(t => t.Reservations).Concat(export.Paths.SelectMany(p => p.Reservations));
        return new Workbook(
            [new Sheet(UiLanguage.Pick(export.NamePl, export.NameEn), PersonColumns(text), [.. rows.Select(r => Person(r, text, zone))])]);
    }

    private static Column[] PersonColumns(IStringLocalizer<ScheduleResource> text) =>
    [
        new(text["Export.ReservationId"], 10), new(text["Export.Status"], 22), new(text["Export.Kind"], 18), new(text["Export.Person"], 26),
        new(text["Export.Email"], 30), new(text["Export.Participants"], 11), new(text["Export.Guardians"], 11), new(text["Export.Places"], 9),
        new(text["Export.Institution"], 30), new(text["Export.InstitutionAddress"], 30), new(text["Export.GroupDescription"], 30),
        new(text["Export.BusParking"], 12), new(text["Export.CreatedAt"], 18), new(text["Export.Note"], 40),
    ];

    private static IReadOnlyList<Cell> Person(PanelReservationRow row, IStringLocalizer<ScheduleResource> text, TimeZoneInfo zone) =>
    [
        Cell.Of(row.Id), Cell.Of(text[$"Mine.Status.{row.Status}"].Value), Cell.Of(text[$"Reserve.Kind.{row.Kind}"].Value),
        Cell.Of(row.PersonName), Cell.Of(row.Email), Cell.Of(row.Participants), Cell.Of(row.Guardians), Cell.Of(row.Places),
        Cell.Of(row.InstitutionName), Cell.Of(row.InstitutionAddress), Cell.Of(row.GroupDescription),
        Cell.Of(row.NeedsBusParking ? text["Export.Yes"].Value : null), Cell.Of(row.CreatedAt, zone), Cell.Of(row.CancellationNote),
    ];

    private static string? Time(TimeOnly? time) => time?.ToString("HH:mm", CultureInfo.InvariantCulture);
}