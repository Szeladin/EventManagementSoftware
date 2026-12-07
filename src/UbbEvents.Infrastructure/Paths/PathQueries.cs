using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Paths;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Paths;

public sealed class PathQueries(IDbContextFactory<AppDbContext> factory) : IPathQueries
{
    public async Task<IReadOnlyList<PathRow>> ListAsync(int mainEventId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Paths.AsNoTracking()
            .Where(p => p.MainEventId == mainEventId)
            .OrderBy(p => p.Date)
            .ThenBy(p => p.NamePl)
            .ThenBy(p => p.Id)
            .Select(p => new PathRow(
                p.Id, p.NamePl, p.NameEn, p.Date, p.Mode, p.Capacity, p.ReservedPlaces, p.AllowedKinds, p.IsPublished, p.Status,
                p.Slots.Count, p.Points.Count))
            .ToListAsync(ct);
    }

    public async Task<PathEditor?> EditorAsync(int pathId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var path = await db.Paths.Include(p => p.Slots).Include(p => p.Points).AsSplitQuery().FirstOrDefaultAsync(p => p.Id == pathId, ct);
        if (path is null)
        {
            return null;
        }

        var slotIds = path.Slots.Select(s => s.SlotId).ToList();
        var terms = await TermRows(db).Where(t => slotIds.Contains(t.SlotId)).ToListAsync(ct);
        return new PathEditor(
            path.Id,
            path.MainEventId,
            new PathDetails(
                path.NamePl, path.NameEn, path.DescriptionPl, path.DescriptionEn, path.Date, path.MeetingPoint, path.MeetingTime,
                path.Mode, path.Capacity, path.AllowedKinds),
            path.ReservedPlaces,
            path.IsPublished,
            path.Status,
            path.CancellationMessage,
            path.ImageId,
            PathVersion.Of(path),
            [.. terms.OrderBy(t => t.StartTime).ThenBy(t => t.SlotId).Select(t => t.ToRow())],
            [.. path.Points.OrderBy(p => p.StartTime).ThenBy(p => p.Id)
                .Select(p => new PathPointRow(p.Id, p.StartTime, p.EndTime, p.NamePl, p.NameEn, p.Place))],
            await db.Reservations.AnyAsync(r => r.PathId == pathId, ct));
    }

    public async Task<IReadOnlyList<PathTermRow>> DayTermsAsync(int mainEventId, DateOnly day, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var terms = await TermRows(db).Where(t => t.MainEventId == mainEventId && t.Date == day).ToListAsync(ct);
        return [.. terms.OrderBy(t => t.StartTime).ThenBy(t => t.Title).Select(t => t.ToRow())];
    }

    private static IQueryable<TermData> TermRows(AppDbContext db) =>
        from slot in db.Slots.AsNoTracking()
        join offer in db.Offers on slot.OfferId equals offer.Id
        join location in db.Locations on slot.LocationId equals location.Id
        join b in db.Buildings on location.BuildingId equals b.Id into buildings
        from building in buildings.DefaultIfEmpty()
        where offer.Status == OfferStatus.Scheduled || offer.Status == OfferStatus.Completed
        select new TermData
        {
            SlotId = slot.Id,
            OfferId = offer.Id,
            MainEventId = offer.MainEventId,
            Title = offer.Title,
            Date = slot.Date,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Place = building != null ? building.Name + ", " + location.Name : location.Name,
            Capacity = slot.Capacity,
            ReservedPlaces = slot.ReservedPlaces,
            IsCancelled = slot.Status == SlotStatus.Cancelled,
        };

    private sealed class TermData
    {
        public int SlotId { get; init; }
        public int OfferId { get; init; }
        public int MainEventId { get; init; }
        public string Title { get; init; } = string.Empty;
        public DateOnly Date { get; init; }
        public TimeOnly StartTime { get; init; }
        public TimeOnly EndTime { get; init; }
        public string Place { get; init; } = string.Empty;
        public int? Capacity { get; init; }
        public int ReservedPlaces { get; init; }
        public bool IsCancelled { get; init; }

        public PathTermRow ToRow() =>
            new(SlotId, OfferId, Title, StartTime, EndTime, Place, Capacity, ReservedPlaces, IsCancelled);
    }
}