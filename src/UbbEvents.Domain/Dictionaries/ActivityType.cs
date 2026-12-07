namespace UbbEvents.Domain.Dictionaries;

public sealed class ActivityType : DictionaryEntry
{
    internal ActivityType()
    {
    }

    public bool HasSchedule { get; private set; } = true;
    public bool HasParticipantLimit { get; private set; } = true;

    public void SetFormSections(bool hasSchedule, bool hasParticipantLimit)
    {
        HasSchedule = hasSchedule;
        HasParticipantLimit = hasParticipantLimit;
    }
}