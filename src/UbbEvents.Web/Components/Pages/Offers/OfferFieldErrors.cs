using Microsoft.AspNetCore.Components.Forms;

namespace UbbEvents.Web.Components.Pages.Offers;

public sealed record OfferFieldError(string ElementId, string Message);

public static class OfferFieldErrors
{
    private static readonly (string Field, string ElementId)[] Fields =
    [
        (nameof(OfferFormModel.MainEventId), "o-main-event"),
        (nameof(OfferFormModel.ActivityTypeId), "o-type"),
        (nameof(OfferFormModel.Title), "o-title"),
        (nameof(OfferFormModel.Description), "o-description"),
        (nameof(OfferFormModel.ScienceFieldId), "o-field"),
        (nameof(OfferFormModel.TargetGroupId), "o-group"),
        (nameof(OfferFormModel.DurationMinutes), "o-duration"),
        (nameof(OfferFormModel.Repetitions), "o-repetitions"),
        (nameof(OfferFormModel.MaxParticipants), "o-participants"),
        (nameof(OfferFormModel.PreferredLocationId), "o-location"),
        (nameof(OfferFormModel.MaterialsNote), "o-materials"),
        (nameof(OfferFormModel.Leaders), "o-leaders"),
    ];

    public static IReadOnlyList<OfferFieldError> Of(EditContext context)
    {
        var named = Fields
            .SelectMany(f => context.GetValidationMessages(context.Field(f.Field)).Select(m => new OfferFieldError(f.ElementId, m)))
            .ToList();
        var other = context.GetValidationMessages().Except(named.Select(e => e.Message)).Select(m => new OfferFieldError("o-equipment", m));
        return [.. named.Concat(other)];
    }
}
