namespace UbbEvents.Application.Privacy;

public enum ClauseState
{
    Current = 0,
    Planned = 1,
    Past = 2,
}

public sealed record ClauseVersionItem(
    int VersionNo,
    string ContentPl,
    string? ContentEn,
    DateOnly ValidFrom,
    DateTimeOffset CreatedAt,
    ClauseState State,
    bool HasPlaceholders);

public sealed record ClauseInput(string? ContentPl, string? ContentEn, DateOnly ValidFrom, int LastVersionNo);
