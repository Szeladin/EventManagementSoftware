using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Registrations;

public sealed class PathPoint
{
    public const int NameMaxLength = 200;
    public const int PlaceMaxLength = 200;

    private PathPoint()
    {
    }

    public int Id { get; private set; }
    public int PathId { get; private set; }
    public TimeOnly StartTime { get; private set; }
    public TimeOnly EndTime { get; private set; }
    public string NamePl { get; private set; } = string.Empty;
    public string? NameEn { get; private set; }
    public string? Place { get; private set; }

    internal static PathPoint Create(PathPointInput input)
    {
        var point = new PathPoint();
        point.Apply(input);
        return point;
    }

    internal bool SameAs(PathPoint other) =>
        StartTime == other.StartTime && EndTime == other.EndTime && NamePl == other.NamePl;

    internal void Apply(PathPointInput input)
    {
        if (input.EndTime <= input.StartTime)
        {
            throw new DomainException(DomainErrors.PathPointTimes);
        }

        var namePl = Text.Required(input.NamePl, NameMaxLength);
        var nameEn = Text.Optional(input.NameEn, NameMaxLength);
        var place = Text.Optional(input.Place, PlaceMaxLength);
        StartTime = input.StartTime;
        EndTime = input.EndTime;
        NamePl = namePl;
        NameEn = nameEn;
        Place = place;
    }
}