using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using UbbEvents.Application.Common;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Offers;
using UbbEvents.Web.Formatting;
using UbbEvents.Web.Security;

namespace UbbEvents.Web.Exports;

public static class ExportEndpoints
{
    public const string OffersPath = "admin/exports/oferty";
    public const string EquipmentPath = "admin/exports/sprzet";
    public const string SchedulePath = "admin/exports/harmonogram";
    public const string ReservationsPath = "admin/exports/rezerwacje";

    public static void MapExports(this IEndpointRouteBuilder app)
    {
        app.MapGet("/" + OffersPath, OffersAsync).RequireAuthorization(Policies.ReviewOffers);
        app.MapGet("/" + EquipmentPath, EquipmentAsync).RequireAuthorization(Policies.ReviewOffers);
        app.MapGet("/" + SchedulePath, ScheduleAsync).RequireAuthorization(Permissions.PlanSchedule);
        app.MapGet("/" + ReservationsPath, ReservationsAsync).RequireAuthorization(Permissions.ManageReservations);
    }

    public static string EquipmentHref(OfferReviewFilter filter) =>
        Href(EquipmentPath, new OfferReviewFilter(
            EditionId: filter.EditionId, UnitId: filter.UnitId, ActivityTypeId: filter.ActivityTypeId, AllEditions: filter.AllEditions,
            MainEventId: filter.MainEventId));

    public static string OffersHref(OfferReviewFilter filter) => Href(OffersPath, filter);

    public static string ScheduleHref(int? mainEventId) => mainEventId is int id ? $"{SchedulePath}?event={id}" : SchedulePath;

    public static string ReservationsHref(ReservationExportScope scope, int id) => scope switch
    {
        ReservationExportScope.Term => $"{ReservationsPath}?term={id}",
        ReservationExportScope.Path => $"{ReservationsPath}?path={id}",
        _ => $"{ReservationsPath}?event={id}",
    };

    private static string Href(string path, OfferReviewFilter filter)
    {
        var query = new List<string>();
        void Add(string name, object? value)
        {
            if (value is not null && value.ToString() is { Length: > 0 } text)
            {
                query.Add($"{name}={Uri.EscapeDataString(text)}");
            }
        }

        Add("search", filter.Search);
        Add("edition", filter.EditionId);
        Add("event", filter.MainEventId);
        Add("unit", filter.UnitId);
        Add("type", filter.ActivityTypeId);
        Add("status", filter.Status);
        Add("recommendation", filter.Recommendation);
        Add("queue", filter.Worklist == OfferWorklist.All ? null : filter.Worklist);
        Add("sort", filter.Sort == OfferSort.NewestFirst ? null : filter.Sort);
        Add("all", filter.AllEditions ? "true" : null);
        foreach (var id in filter.Ids ?? [])
        {
            Add("ids", id);
        }

        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }

    private static async Task<IResult> OffersAsync(
        string? search, int? edition, [FromQuery(Name = "event")] int? mainEvent, int? unit, int? type, OfferStatus? status, OfferRecommendation? recommendation,
        OfferWorklist? queue, OfferSort? sort, bool? all, int[]? ids, ExportOffers export, IWorkbookWriter writer,
        IStringLocalizer<OffersResource> text, TimeProvider time, HttpContext http, CancellationToken ct)
    {
        var filter = new OfferReviewFilter(
            search, edition, unit, type, status, recommendation, queue ?? OfferWorklist.All, sort ?? OfferSort.NewestFirst, all ?? false,
            ids is { Length: > 0 } ? ids : null, mainEvent);
        var data = await export.ExecuteAsync(filter, ct);
        var first = data.Offers.Count > 0 ? data.Offers[0] : null;
        var scope = first is null ? null
            : mainEvent is not null ? UiLanguage.Pick(first.MainEventNamePl, first.MainEventNameEn)
            : edition is not null ? UiLanguage.Pick(first.EditionNamePl, first.EditionNameEn) : null;
        return ExportFiles.File(writer, OfferSheets.Build(data, text, time.LocalTimeZone), ExportFiles.Name(text["Export.OffersFile"], scope, text["Export.All"], time.Today()), http);
    }

    private static async Task<IResult> EquipmentAsync(
        int? edition, [FromQuery(Name = "event")] int? mainEvent, int? unit, int? type, bool? all, ExportEquipment export, IWorkbookWriter writer, IStringLocalizer<OffersResource> text,
        GetOfferReviewOptions options, TimeProvider time, HttpContext http, CancellationToken ct)
    {
        var data = await export.ExecuteAsync(new OfferReviewFilter(EditionId: edition, UnitId: unit, ActivityTypeId: type, AllEditions: all ?? false, MainEventId: mainEvent), ct);
        var names = edition is null && mainEvent is null ? null : await options.ExecuteAsync(ct);
        var scope = names?.MainEvents.FirstOrDefault(m => m.Id == mainEvent) is { } chosenEvent ? UiLanguage.Pick(chosenEvent.NamePl, chosenEvent.NameEn)
            : names?.Editions.FirstOrDefault(e => e.Id == edition) is { } chosen ? UiLanguage.Pick(chosen.NamePl, chosen.NameEn) : null;
        return ExportFiles.File(writer, EquipmentSheets.Build(data, text), ExportFiles.Name(text["Export.EquipmentFile"], scope, text["Export.All"], time.Today()), http);
    }

    private static async Task<IResult> ScheduleAsync(
        [FromQuery(Name = "event")] int? mainEvent, ExportSchedule export, IWorkbookWriter writer, IStringLocalizer<ScheduleResource> text,
        TimeProvider time, HttpContext http, CancellationToken ct)
    {
        var rows = await export.ExecuteAsync(mainEvent, ct);
        var scope = mainEvent is not null && rows.Count > 0 ? UiLanguage.Pick(rows[0].MainEventNamePl, rows[0].MainEventNameEn) : null;
        return ExportFiles.File(writer, ScheduleSheets.Build(rows, text), ExportFiles.Name(text["Export.File"], scope, text["Export.All"], time.Today()), http);
    }

    private static async Task<IResult> ReservationsAsync(
        [FromQuery(Name = "event")] int? mainEvent, int? term, int? path, ExportReservations export, IWorkbookWriter writer,
        IStringLocalizer<ScheduleResource> text, TimeProvider time, HttpContext http, CancellationToken ct)
    {
        (ReservationExportScope Scope, int Id)? target = (mainEvent, term, path) switch
        {
            ({ } id, null, null) => (ReservationExportScope.MainEvent, id),
            (null, { } id, null) => (ReservationExportScope.Term, id),
            (null, null, { } id) => (ReservationExportScope.Path, id),
            _ => null,
        };
        if (target is not { } chosen)
        {
            return Results.BadRequest();
        }

        if (await export.ExecuteAsync(chosen.Scope, chosen.Id, ct) is not { } data)
        {
            return Results.NotFound();
        }

        var workbook = chosen.Scope == ReservationExportScope.MainEvent
            ? ReservationSheets.ForEvent(data, text, time.LocalTimeZone)
            : ReservationSheets.ForTarget(data, text, time.LocalTimeZone);
        var name = ExportFiles.Name(text["Export.ReservationsFile"], UiLanguage.Pick(data.NamePl, data.NameEn), text["Export.All"], time.Today());
        return ExportFiles.File(writer, workbook, name, http);
    }
}