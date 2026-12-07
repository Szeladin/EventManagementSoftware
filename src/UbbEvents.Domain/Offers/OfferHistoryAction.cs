namespace UbbEvents.Domain.Offers;

public enum OfferHistoryAction
{
    Created = 0,
    Updated = 1,
    Submitted = 2,
    Cancelled = 3,
    Recommended = 4,
    NotRecommended = 5,
    Accepted = 6,
    Rejected = 7,
    Returned = 8,
    Scheduled = 9,
    Unscheduled = 10,
    ChangeRequested = 11,
    ChangeAccepted = 12,
    ChangeRejected = 13,
    ChangeWithdrawn = 14,
    ImageRemoved = 15,
    Completed = 16,
    CancelledByOrganizer = 17,
}
