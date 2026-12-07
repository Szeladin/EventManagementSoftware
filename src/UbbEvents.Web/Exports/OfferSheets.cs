using Microsoft.Extensions.Localization;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Offers;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Exports;

public static class OfferSheets
{
    public static Workbook Build(OfferExport export, IStringLocalizer<OffersResource> text, TimeZoneInfo zone)
    {
        Column[] offerColumns =
        [
            new(text["Export.Id"], 8), new(text["Export.Title"], 40), new(text["Export.Status"], 16), new(text["Export.Recommendation"], 16),
            new(text["Export.Edition"], 24), new(text["Export.MainEvent"], 22), new(text["Export.Unit"], 28), new(text["Export.ActivityType"], 18),
            new(text["Export.ScienceField"], 24), new(text["Export.TargetGroup"], 20), new(text["Export.Duration"], 12),
            new(text["Export.Repetitions"], 12), new(text["Export.MaxParticipants"], 12), new(text["Export.Author"], 24),
            new(text["Export.AuthorEmail"], 28), new(text["Export.SubmittedAt"], 18), new(text["Export.UpdatedAt"], 18),
        ];
        var offers = export.Offers.Select(o => (IReadOnlyList<Cell>)
        [
            Cell.Of(o.Id), Cell.Of(o.Title), Cell.Of(text[$"Status.{o.Status}"].Value), Cell.Of(text[$"Recommendation.{o.Recommendation}"].Value),
            Cell.Of(UiLanguage.Pick(o.EditionNamePl, o.EditionNameEn)), Cell.Of(UiLanguage.Pick(o.MainEventNamePl, o.MainEventNameEn)),
            Cell.Of(Name(o.UnitNamePl, o.UnitNameEn)), Cell.Of(Name(o.ActivityTypeNamePl, o.ActivityTypeNameEn)),
            Cell.Of(Name(o.ScienceFieldNamePl, o.ScienceFieldNameEn)), Cell.Of(Name(o.TargetGroupNamePl, o.TargetGroupNameEn)),
            Cell.Of(o.DurationMinutes), Cell.Of(o.Repetitions), Cell.Of(o.MaxParticipants), Cell.Of(o.AuthorName), Cell.Of(o.AuthorEmail),
            Cell.Of(o.SubmittedAt, zone), Cell.Of(o.UpdatedAt, zone),
        ]).ToList();

        Column[] leaderColumns =
        [
            new(text["Export.Id"], 8), new(text["Export.Title"], 40), new(text["Export.FirstName"], 18), new(text["Export.LastName"], 22),
            new(text["Export.Email"], 30),
        ];
        var leaders = export.Leaders.Select(l => (IReadOnlyList<Cell>)
            [Cell.Of(l.OfferId), Cell.Of(l.Title), Cell.Of(l.FirstName), Cell.Of(l.LastName), Cell.Of(LeaderText.Email(l.Email))]).ToList();

        return new Workbook([new Sheet(text["Export.OffersSheet"], offerColumns, offers), new Sheet(text["Export.LeadersSheet"], leaderColumns, leaders)]);
    }

    private static string? Name(string? pl, string? en) => pl is null ? null : UiLanguage.Pick(pl, en);
}