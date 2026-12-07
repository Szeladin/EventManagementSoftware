namespace UbbEvents.Application.Accounts;

public sealed record PersonalData(
    IReadOnlyDictionary<string, string> Account,
    IReadOnlyList<PersonalReservation> Reservations,
    IReadOnlyList<PersonalWaitlistEntry> Waitlist,
    IReadOnlyList<PersonalConsent> Consents,
    IReadOnlyList<PersonalLeaderEntry> Leading);

public sealed record PersonalReservation(
    int Id,
    string Activity,
    DateOnly Date,
    TimeOnly? Start,
    string Kind,
    string Status,
    int Participants,
    int Guardians,
    string? InstitutionName,
    string? InstitutionAddress,
    string? GroupDescription,
    bool NeedsBusParking,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CancelledAt);

public sealed record PersonalWaitlistEntry(
    int Id,
    string Activity,
    DateOnly Date,
    TimeOnly Start,
    string Kind,
    string Status,
    int Participants,
    int Guardians,
    string? InstitutionName,
    string? InstitutionAddress,
    string? GroupDescription,
    DateTimeOffset CreatedAt);

public sealed record PersonalConsent(int ClauseVersion, string Context, int? ReservationId, DateTimeOffset GivenAt);

public sealed record PersonalLeaderEntry(int OfferId, string Offer, string FirstName, string LastName, string Email);
