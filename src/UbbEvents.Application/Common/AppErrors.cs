namespace UbbEvents.Application.Common;

public static class AppErrors
{
    public const string NotFound = "NotFound";
    public const string Concurrency = "Concurrency";
    public const string DuplicateName = "DuplicateName";
    public const string InUse = "InUse";
    public const string ProposedOptionDeleted = "ProposedOptionDeleted";
    public const string EditionHasActiveOffers = "EditionHasActiveOffers";
    public const string EditionHadReservations = "EditionHadReservations";
    public const string EditionNameMismatch = "EditionNameMismatch";
    public const string CancelledOfferInPath = "CancelledOfferInPath";
    public const string RegistrationFailed = "RegistrationFailed";
    public const string TwoFactorRequired = "TwoFactorRequired";
    public const string IncorrectPassword = "IncorrectPassword";
    public const string EmailTaken = "EmailTaken";
    public const string ScheduleOutsideDates = "ScheduleOutsideDates";
    public const string ScopeExists = "ScopeExists";
    public const string OfferWindowClosed = "OfferWindowClosed";
    public const string OptionUnavailable = "OptionUnavailable";
    public const string OfferEventEnded = "OfferEventEnded";
    public const string ImageTooLarge = "ImageTooLarge";
    public const string ImageInvalid = "ImageInvalid";
    public const string ImageUploadLimit = "ImageUploadLimit";
    public const string OutsideScope = "OutsideScope";
    public const string ApprovalWindowClosed = "ApprovalWindowClosed";
    public const string TooManySelected = "TooManySelected";
    public const string SlotConflict = "SlotConflict";
    public const string CapacityExceedsRoom = "CapacityExceedsRoom";
    public const string MoveNeedsConfirmation = "MoveNeedsConfirmation";
    public const string SlotBreaksPath = "SlotBreaksPath";
    public const string ChangeBlocked = "ChangeBlocked";
    public const string OfferHasReservations = "OfferHasReservations";
    public const string NoPlaces = "NoPlaces";
    public const string ClauseRequired = "ClauseRequired";
    public const string AlreadyOnWaitlist = "AlreadyOnWaitlist";
    public const string PrivateReservationExists = "PrivateReservationExists";
    public const string OfferInPath = "OfferInPath";
}