using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Programme;

public sealed record PublicMainEvent(int Id, string NamePl, string? NameEn);

public sealed record PublicEdition(
    int Id,
    string NamePl,
    string? NameEn,
    string? DescriptionPl,
    string? DescriptionEn,
    DateOnly StartDate,
    DateOnly EndDate,
    TimeWindowState Registration,
    DateOnly? RegistrationOpensOn,
    DateOnly? RegistrationClosesOn,
    DateOnly? OffersOpenUntil,
    IReadOnlyList<PublicMainEvent> MainEvents,
    Guid? ImageId);