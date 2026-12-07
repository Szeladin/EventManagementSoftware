using System.Text;
using Microsoft.Extensions.Localization;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Components.Pages.Reservations;

public static class CalendarEndpoints
{
    public const string AllPath = "reservations/kalendarz";

    public static void MapReservationCalendar(this IEndpointRouteBuilder app)
    {
        app.MapGet("/" + AllPath, (ListMyCalendar list, IStringLocalizer<ScheduleResource> text, TimeProvider time, CancellationToken ct) =>
            FileAsync(list, null, text, time, ct)).RequireAuthorization();
        app.MapGet("/" + AllPath + "/{id:int}", (int id, ListMyCalendar list, IStringLocalizer<ScheduleResource> text, TimeProvider time, CancellationToken ct) =>
            FileAsync(list, id, text, time, ct)).RequireAuthorization();
    }

    public static string OnePath(int reservationId) => $"{AllPath}/{reservationId}";

    private static async Task<IResult> FileAsync(
        ListMyCalendar list, int? reservationId, IStringLocalizer<ScheduleResource> text, TimeProvider time, CancellationToken ct)
    {
        var items = await list.ExecuteAsync(reservationId, ct);
        if (reservationId is not null && items.Count == 0)
        {
            return Results.NotFound();
        }

        var content = CalendarFile.Build([.. items.Select(item => Event(item.Row, text))], time.LocalTimeZone, time.GetUtcNow());
        var name = reservationId is int id ? $"rezerwacja-{id}.ics" : "rezerwacje.ics";
        return Results.File(Encoding.UTF8.GetBytes(content), CalendarFile.ContentType, name);
    }

    private static CalendarEvent Event(MyReservationRow row, IStringLocalizer<ScheduleResource> text)
    {
        var people = row.Kind == ReservationKind.Group
            ? text["Mine.Group", row.InstitutionName!, row.Participants, row.Guardians].Value
            : text["Mine.Private", row.Participants].Value;
        var description = new StringBuilder(people);
        if (row.Plan is { Count: > 0 } plan)
        {
            description.Append('\n').Append(text["Program.Path.Plan"].Value).Append(':');
            foreach (var step in plan)
            {
                description.Append('\n').Append(DateText.TimeRange(step.StartTime, step.EndTime)).Append(' ').Append(step.Title);
                if (step.IsCancelled)
                {
                    description.Append(" (").Append(text["Program.Cancelled"].Value).Append(')');
                }
            }
        }

        return new CalendarEvent(
            CalendarFile.Uid(row.Id),
            UiLanguage.Pick(row.Title, row.TitleEn),
            row.Date.ToDateTime(row.StartTime),
            row.Date.ToDateTime(row.EndTime),
            row.Place.Length > 0 ? row.Place : null,
            description.ToString());
    }
}