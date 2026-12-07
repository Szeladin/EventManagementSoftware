namespace UbbEvents.Domain.Offers;

public enum OfferStatus
{
    Draft = 0,
    Submitted = 1,
    Accepted = 2,
    Rejected = 3,
    ReturnedForCorrection = 4,
    Scheduled = 5,
    Completed = 6,
    Cancelled = 7,
}