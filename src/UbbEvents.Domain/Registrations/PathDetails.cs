namespace UbbEvents.Domain.Registrations;

public sealed record PathDetails(
    string NamePl,
    string? NameEn,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly Date,
    string? MeetingPoint,
    TimeOnly? MeetingTime,
    PathMode Mode,
    int? Capacity,
    ReservationKinds AllowedKinds);

public sealed record PathPointInput(TimeOnly StartTime, TimeOnly EndTime, string NamePl, string? NameEn, string? Place);