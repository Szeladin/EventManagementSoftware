using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Editions;

public sealed class MainEvent
{
    private MainEvent()
    {
    }

    internal MainEvent(
        string namePl, string? nameEn, string? descriptionPl, string? descriptionEn, DateOnly startDate, DateOnly endDate)
    {
        Change(namePl, nameEn, descriptionPl, descriptionEn, startDate, endDate);
    }

    public int Id { get; private set; }
    public int EditionId { get; private set; }
    public string NamePl { get; private set; } = string.Empty;
    public string? NameEn { get; private set; }
    public string? DescriptionPl { get; private set; }
    public string? DescriptionEn { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public Guid? ImageId { get; internal set; }

    internal void Change(
        string namePl, string? nameEn, string? descriptionPl, string? descriptionEn, DateOnly startDate, DateOnly endDate)
    {
        if (endDate < startDate)
        {
            throw new DomainException(DomainErrors.DateRange);
        }

        NamePl = Text.Required(namePl, Edition.NameMaxLength);
        NameEn = Text.Optional(nameEn, Edition.NameMaxLength);
        DescriptionPl = Text.Optional(descriptionPl, Edition.DescriptionMaxLength);
        DescriptionEn = Text.Optional(descriptionEn, Edition.DescriptionMaxLength);
        StartDate = startDate;
        EndDate = endDate;
    }
}