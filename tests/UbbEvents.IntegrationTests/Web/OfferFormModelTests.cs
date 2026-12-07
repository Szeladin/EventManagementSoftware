using Microsoft.AspNetCore.Components.Forms;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.Design;
using UbbEvents.Web.Components.Pages.Offers;

namespace UbbEvents.IntegrationTests.Web;

public sealed class OfferFormModelTests
{
    private static List<string> Invalid(OfferFormModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return [.. results.SelectMany(r => r.MemberNames)];
    }

    private static OfferFormModel Draft() => new() { MainEventId = 5, Title = "Druk 3D" };

    [Fact]
    public void DraftNeedsOnlyTitleAndEvent() => Assert.Empty(Invalid(Draft()));

    [Fact]
    public void SubmissionNeedsTheWholeOffer()
    {
        var model = Draft();
        model.RequireComplete = true;

        Assert.Equal(
            [
                nameof(OfferFormModel.ActivityTypeId), nameof(OfferFormModel.ScienceFieldId), nameof(OfferFormModel.TargetGroupId),
                nameof(OfferFormModel.Description), nameof(OfferFormModel.DurationMinutes), nameof(OfferFormModel.Repetitions),
                nameof(OfferFormModel.MaxParticipants), nameof(OfferFormModel.Leaders),
            ],
            Invalid(model));
    }

    [Fact]
    public void StandSkipsScheduleAndLimit()
    {
        var model = Draft();
        model.RequireComplete = true;
        model.HasSchedule = false;
        model.HasParticipantLimit = false;
        model.DurationMinutes = 90;

        Assert.DoesNotContain(nameof(OfferFormModel.Repetitions), Invalid(model));
        Assert.DoesNotContain(nameof(OfferFormModel.MaxParticipants), Invalid(model));
        Assert.Null(model.ToInput(null, null).Content.DurationMinutes);
    }

    [Fact]
    public void HiddenFieldDoesNotBlockSaving()
    {
        var model = Draft();
        (model.DurationMinutes, model.Repetitions, model.MaxParticipants) = (-1, 0, 999_999);
        string[] numbers = [nameof(OfferFormModel.DurationMinutes), nameof(OfferFormModel.Repetitions), nameof(OfferFormModel.MaxParticipants)];
        Assert.Equal(numbers, Invalid(model));

        (model.HasSchedule, model.HasParticipantLimit) = (false, true);
        Assert.Equal([nameof(OfferFormModel.MaxParticipants)], Invalid(model));

        model.HasParticipantLimit = false;
        Assert.Empty(Invalid(model));
    }

    [Fact]
    public void EveryErrorIsListedWithItsField()
    {
        var model = new OfferFormModel { RequireComplete = true };
        model.Equipment.Add(new OfferEquipmentModel(1, "Rzutnik"));
        var context = new EditContext(model);
        using var validation = context.EnableDataAnnotationsValidation(new ServiceContainer());
        var other = new ValidationMessageStore(context);
        other.Add(new FieldIdentifier(model.Equipment[0], nameof(OfferEquipmentModel.Quantity)), "Zła liczba sztuk.");

        Assert.False(context.Validate());
        var errors = OfferFieldErrors.Of(context);

        Assert.Equal(
            ["o-main-event", "o-type", "o-title", "o-description", "o-field", "o-group", "o-duration", "o-repetitions", "o-participants", "o-leaders", "o-equipment"],
            errors.Select(e => e.ElementId));
        Assert.Equal("Zła liczba sztuk.", errors[^1].Message);
        Assert.Equal(context.GetValidationMessages().Order(), errors.Select(e => e.Message).Order());
    }
}
