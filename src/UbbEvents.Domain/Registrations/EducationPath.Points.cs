using UbbEvents.Domain.Common;

namespace UbbEvents.Domain.Registrations;

public sealed partial class EducationPath
{
    public PathPoint AddPoint(PathPointInput input)
    {
        EnsureActive();
        if (points.Count >= MaxPoints)
        {
            throw new DomainException(DomainErrors.PathPointsLimit);
        }

        var point = PathPoint.Create(input);
        points.Add(point);
        return point;
    }

    public void UpdatePoint(int pointId, PathPointInput input)
    {
        EnsureActive();
        Point(pointId).Apply(input);
    }

    public void RemovePoint(int pointId)
    {
        EnsureActive();
        points.Remove(Point(pointId));
    }

    public int CopyPoints(EducationPath source)
    {
        EnsureActive();
        if (ReferenceEquals(source, this) || source.MainEventId != MainEventId || source.Date != Date)
        {
            throw new DomainException(DomainErrors.PathSlotsMismatch);
        }

        var missing = source.points.Where(p => !points.Any(own => own.SameAs(p))).ToList();
        if (points.Count + missing.Count > MaxPoints)
        {
            throw new DomainException(DomainErrors.PathPointsLimit);
        }

        foreach (var point in missing)
        {
            points.Add(PathPoint.Create(new PathPointInput(point.StartTime, point.EndTime, point.NamePl, point.NameEn, point.Place)));
        }

        return missing.Count;
    }

    private PathPoint Point(int pointId) =>
        points.FirstOrDefault(p => p.Id == pointId) ?? throw new DomainException(DomainErrors.PathPointNotFound);
}