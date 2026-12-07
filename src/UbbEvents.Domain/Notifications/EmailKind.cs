namespace UbbEvents.Domain.Notifications;

public sealed record EmailField(int Index, string Key, string NamePl, string NameEn)
{
    public string Token(bool english) => "{" + (english ? NameEn : NamePl) + "}";

    public bool Matches(string name) =>
        string.Equals(name, NamePl, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, NameEn, StringComparison.OrdinalIgnoreCase);
}

public sealed record EmailKind(
    string Code, string Group, IReadOnlyList<EmailField> Fields, bool HasButton, bool SharedNote = false);

public static class EmailKinds
{
    public const string AccountGroup = "Account";
    public const string OffersGroup = "Offers";
    public const string ReservationsGroup = "Reservations";

    public const string Confirm = "Confirm";
    public const string Reset = "Reset";
    public const string ResetCode = "ResetCode";
    public const string AccountInactive = "AccountInactive";
    public const string EmailChanged = "EmailChanged";
    public const string TwoFactorFailed = "TwoFactorFailed";
    public const string PanelAccess = "PanelAccess";
    public const string OfferSubmitted = "OfferSubmitted";
    public const string OfferAccepted = "OfferAccepted";
    public const string OfferRejected = "OfferRejected";
    public const string OfferReturned = "OfferReturned";
    public const string OfferCommented = "OfferCommented";
    public const string OfferChangeAccepted = "OfferChangeAccepted";
    public const string OfferChangeRejected = "OfferChangeRejected";
    public const string OfferImageRemoved = "OfferImageRemoved";
    public const string OfferCancelled = "OfferCancelled";
    public const string OfferScheduled = "OfferScheduled";
    public const string OfferTermsChanged = "OfferTermsChanged";
    public const string ReservationConfirmed = "ReservationConfirmed";
    public const string ReservationReminder = "ReservationReminder";
    public const string ReservationCancelled = "ReservationCancelled";
    public const string ReservationCancelledByOrganizer = "ReservationCancelledByOrganizer";
    public const string ReservationChanged = "ReservationChanged";
    public const string TermMoved = "TermMoved";
    public const string PathTermCancelled = "PathTermCancelled";
    public const string WaitlistBooked = "WaitlistBooked";
    public const string WaitlistExpired = "WaitlistExpired";

    private static readonly EmailField Title = new(0, "Title", "Tytuł", "Title");
    private static readonly EmailField Edition = new(1, "Edition", "Edycja", "Edition");
    private static readonly EmailField Date = new(1, "Date", "Data", "Date");
    private static readonly EmailField Time = new(2, "Time", "Godziny", "Time");
    private static readonly EmailField Place = new(3, "Place", "Miejsce", "Place");
    private static readonly EmailField Seats = new(4, "Seats", "LiczbaMiejsc", "Seats");
    private static readonly EmailField PreviousTerm = new(5, "PreviousTerm", "PoprzedniTermin", "PreviousTerm");
    private static readonly EmailField Activity = new(5, "Activity", "Zajęcia", "Activity");
    private static readonly EmailField Roles = new(0, "Roles", "Role", "Roles");
    private static readonly EmailField DeletionDate = new(0, "DeletionDate", "DataUsunięcia", "DeletionDate");

    private static readonly EmailField[] Term = [Title, Date, Time, Place, Seats];

    public static readonly IReadOnlyList<EmailKind> All =
    [
        new(Confirm, AccountGroup, [], HasButton: true, SharedNote: true),
        new(Reset, AccountGroup, [], HasButton: true, SharedNote: true),
        new(ResetCode, AccountGroup, [], HasButton: false, SharedNote: true),
        new(AccountInactive, AccountGroup, [DeletionDate], HasButton: true),
        new(EmailChanged, AccountGroup, [], HasButton: false),
        new(TwoFactorFailed, AccountGroup, [], HasButton: true),
        new(PanelAccess, AccountGroup, [Roles], HasButton: true),
        new(OfferSubmitted, OffersGroup, [Title, Edition], HasButton: true),
        new(OfferAccepted, OffersGroup, [Title], HasButton: true),
        new(OfferRejected, OffersGroup, [Title], HasButton: true),
        new(OfferReturned, OffersGroup, [Title], HasButton: true),
        new(OfferCommented, OffersGroup, [Title], HasButton: true),
        new(OfferChangeAccepted, OffersGroup, [Title], HasButton: true),
        new(OfferChangeRejected, OffersGroup, [Title], HasButton: true),
        new(OfferImageRemoved, OffersGroup, [Title], HasButton: true),
        new(OfferCancelled, OffersGroup, [Title], HasButton: true),
        new(OfferScheduled, OffersGroup, [Title], HasButton: true),
        new(OfferTermsChanged, OffersGroup, [Title], HasButton: true),
        new(ReservationConfirmed, ReservationsGroup, Term, HasButton: true),
        new(ReservationReminder, ReservationsGroup, Term, HasButton: true),
        new(ReservationCancelled, ReservationsGroup, Term, HasButton: true),
        new(ReservationCancelledByOrganizer, ReservationsGroup, Term, HasButton: true),
        new(ReservationChanged, ReservationsGroup, Term, HasButton: true),
        new(TermMoved, ReservationsGroup, [.. Term, PreviousTerm], HasButton: true),
        new(PathTermCancelled, ReservationsGroup, [.. Term, Activity], HasButton: true),
        new(WaitlistBooked, ReservationsGroup, Term, HasButton: true),
        new(WaitlistExpired, ReservationsGroup, Term, HasButton: true),
    ];

    public static readonly IReadOnlyList<EmailKind> Editable = [.. All.Where(k => k.Code != ResetCode)];

    public static EmailKind? Find(string? code) => All.FirstOrDefault(k => k.Code == code);
}