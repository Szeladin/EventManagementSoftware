using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Domain.Tests.Registrations;

public class PathPointTests
{
    private static readonly DateOnly FirstDay = new(2027, 5, 20);

    private static readonly MainEvent Event =
        Edition.Create("Dni Laboratoriów", null, null, null, FirstDay, FirstDay.AddDays(2))
            .AddMainEvent("Dni Laboratoriów", null, null, null, FirstDay, FirstDay.AddDays(2));

    private static EducationPath Path(DateOnly? date = null) => EducationPath.Create(
        Event,
        new PathDetails("Grupa 1", null, null, null, date ?? FirstDay, null, null, PathMode.Exclusive, null, ReservationKinds.Group),
        [new PathTerm(1, 0, date ?? FirstDay, new TimeOnly(9, 0), new TimeOnly(10, 0), 25, 0, false)]);

    private static PathPointInput Lunch(int fromHour = 12, int toHour = 13) =>
        new(new TimeOnly(fromHour, 15), new TimeOnly(toHour, 0), " Posiłek ", "Lunch", "Stołówka, budynek C");

    private static string Code(Action action) => Assert.Throws<DomainException>(action).Code;

    [Fact]
    public void PointIsAddedWithTrimmedTexts()
    {
        var path = Path();

        var point = path.AddPoint(Lunch());

        Assert.Equal("Posiłek", point.NamePl);
        Assert.Equal("Stołówka, budynek C", point.Place);
        Assert.Single(path.Points);
    }

    [Fact]
    public void PointNeedsNameAndEndAfterStart()
    {
        var path = Path();

        Assert.Equal(DomainErrors.PathPointTimes, Code(() => path.AddPoint(Lunch(13, 12))));
        Assert.Equal(
            DomainErrors.PathPointTimes,
            Code(() => path.AddPoint(new PathPointInput(new TimeOnly(9, 0), new TimeOnly(9, 0), "Zbiórka", null, null))));
        Assert.Equal(DomainErrors.NameRequired, Code(() => path.AddPoint(Lunch() with { NamePl = " " })));
        Assert.Empty(path.Points);
    }

    [Fact]
    public void PointMayOverlapActivities()
    {
        var path = Path();

        path.AddPoint(new PathPointInput(new TimeOnly(9, 0), new TimeOnly(15, 0), "Wystawa", null, "Hol"));

        Assert.Single(path.Points);
    }

    [Fact]
    public void PointsAreLimited()
    {
        var path = Path();
        for (var i = 0; i < EducationPath.MaxPoints; i++)
        {
            path.AddPoint(Lunch() with { NamePl = $"Punkt {i}" });
        }

        Assert.Equal(DomainErrors.PathPointsLimit, Code(() => path.AddPoint(Lunch())));
    }

    [Fact]
    public void PointsChangeEvenWithReservationsButNotAfterCancellation()
    {
        var path = Path();
        path.Publish();
        TestSetter.Property(path, nameof(EducationPath.ReservedPlaces), 20);
        var point = path.AddPoint(Lunch());

        path.UpdatePoint(point.Id, Lunch() with { NamePl = "Obiad" });
        Assert.Equal("Obiad", path.Points.Single().NamePl);

        path.Cancel(null);
        Assert.Equal(DomainErrors.PathCancelled, Code(() => path.AddPoint(Lunch())));
        Assert.Equal(DomainErrors.PathCancelled, Code(() => path.RemovePoint(point.Id)));
    }

    [Fact]
    public void RemovingMissingPointFails()
    {
        var path = Path();
        var point = path.AddPoint(Lunch());

        Assert.Equal(DomainErrors.PathPointNotFound, Code(() => path.RemovePoint(point.Id + 5)));
        path.RemovePoint(point.Id);
        Assert.Empty(path.Points);
    }

    [Fact]
    public void InvalidChangeLeavesPointUntouched()
    {
        var path = Path();
        var point = path.AddPoint(Lunch());

        Assert.Equal(DomainErrors.PathPointTimes, Code(() => path.UpdatePoint(point.Id, Lunch(14, 13))));
        Assert.Equal(new TimeOnly(12, 15), path.Points.Single().StartTime);
    }

    [Fact]
    public void PointsAreCopiedFromPathOfSameDayWithoutDuplicates()
    {
        var source = Path();
        source.AddPoint(Lunch());
        source.AddPoint(new PathPointInput(new TimeOnly(9, 0), new TimeOnly(9, 15), "Powitanie", null, "L128"));
        var target = Path();
        target.AddPoint(Lunch());

        Assert.Equal(1, target.CopyPoints(source));
        Assert.Equal(["Posiłek", "Powitanie"], target.Points.Select(p => p.NamePl));
        Assert.Equal(0, target.CopyPoints(source));
    }

    [Fact]
    public void PointsAreNotCopiedFromAnotherDay()
    {
        var source = Path(FirstDay.AddDays(1));
        source.AddPoint(Lunch());

        Assert.Equal(DomainErrors.PathSlotsMismatch, Code(() => Path().CopyPoints(source)));
    }
}