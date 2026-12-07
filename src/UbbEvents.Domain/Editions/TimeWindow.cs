using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Editions;

public sealed class TimeWindow
{
    private TimeWindow()
    {
    }

    internal TimeWindow(TimeWindowKind kind, DateOnly opensOn, DateOnly closesOn)
    {
        Kind = kind;
        Change(opensOn, closesOn);
    }

    public int Id { get; private set; }
    public int EditionId { get; private set; }
    public TimeWindowKind Kind { get; private set; }
    public DateOnly OpensOn { get; private set; }
    public DateOnly ClosesOn { get; private set; }
    public TimeWindowState StateOn(DateOnly today) =>
        today < OpensOn ? TimeWindowState.Scheduled
        : today > ClosesOn ? TimeWindowState.Closed
        : TimeWindowState.Open;

    internal void Change(DateOnly opensOn, DateOnly closesOn)
    {
        if (closesOn < opensOn)
        {
            throw new DomainException(DomainErrors.DateRange);
        }

        OpensOn = opensOn;
        ClosesOn = closesOn;
    }
}