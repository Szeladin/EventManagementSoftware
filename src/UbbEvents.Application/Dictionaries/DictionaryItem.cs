namespace UbbEvents.Application.Dictionaries;

public sealed record ActivityTypeSections(bool HasSchedule, bool HasParticipantLimit);
public sealed record DictionaryItem(
    int Id, string NamePl, string? NameEn, int SortOrder, bool IsActive, ActivityTypeSections? Sections = null);