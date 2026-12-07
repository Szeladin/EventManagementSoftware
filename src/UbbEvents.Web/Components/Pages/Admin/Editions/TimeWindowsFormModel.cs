using UbbEvents.Application.Editions;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Web.Components.Pages.Admin.Editions;

public sealed class WindowFormRow(TimeWindowKind kind)
{
    public TimeWindowKind Kind { get; } = kind;

    public DateOnly? OpensOn { get; set; }

    public DateOnly? ClosesOn { get; set; }

    public bool IsComplete => (OpensOn is null) == (ClosesOn is null);

    public WindowDates? ToDates() => OpensOn is { } opens && ClosesOn is { } closes ? new WindowDates(opens, closes) : null;
}

public sealed class TimeWindowsFormModel
{
    public IReadOnlyList<WindowFormRow> Rows { get; } =
        [new(TimeWindowKind.OfferSubmission), new(TimeWindowKind.Approval), new(TimeWindowKind.Registration)];

    public bool IsComplete => Rows.All(r => r.IsComplete);

    public static TimeWindowsFormModel From(EditionDetails edition)
    {
        var model = new TimeWindowsFormModel();
        foreach (var row in model.Rows)
        {
            var window = edition.Windows.FirstOrDefault(w => w.Kind == row.Kind);
            row.OpensOn = window?.OpensOn;
            row.ClosesOn = window?.ClosesOn;
        }

        return model;
    }

    public TimeWindowsInput ToInput(int editionId) => new(editionId, Row(TimeWindowKind.OfferSubmission), Row(TimeWindowKind.Approval), Row(TimeWindowKind.Registration));

    private WindowDates? Row(TimeWindowKind kind) => Rows.Single(r => r.Kind == kind).ToDates();
}