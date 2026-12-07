using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Reservations;

public sealed class ReservationQueries(IDbContextFactory<AppDbContext> factory) : IReservationQueries, IReservationExportQueries
{
    public async Task<IReadOnlyList<MyReservationRow>> MineAsync(string userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var terms = await (
            from reservation in db.Reservations.AsNoTracking()
            join slot in db.Slots on reservation.SlotId equals slot.Id
            join offer in db.Offers on slot.OfferId equals offer.Id
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            where reservation.UserId == userId
            select new MyReservationRow(
                reservation.Id,
                slot.Id,
                offer.Id,
                offer.Title,
                slot.Date,
                slot.StartTime,
                slot.EndTime,
                building != null ? building.Name + ", " + location.Name : location.Name,
                reservation.Kind,
                reservation.ParticipantsCount,
                reservation.GuardiansCount,
                reservation.InstitutionName,
                reservation.InstitutionAddress,
                reservation.GroupDescription,
                reservation.NeedsBusParking,
                reservation.Status,
                reservation.CancellationNote,
                slot.Status == SlotStatus.Cancelled,
                edition.ChangeDeadlineDays))
            .ToListAsync(ct);
        return [.. terms, .. await MyPathsAsync(db, userId, ct)];
    }

    private static async Task<IReadOnlyList<MyReservationRow>> MyPathsAsync(AppDbContext db, string userId, CancellationToken ct)
    {
        var rows = await (
            from reservation in db.Reservations.AsNoTracking()
            join path in db.Paths on reservation.PathId equals (int?)path.Id
            join mainEvent in db.Set<MainEvent>() on path.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where reservation.UserId == userId
            select new { reservation, path.NamePl, path.NameEn, path.Date, path.MeetingPoint, path.Status, edition.ChangeDeadlineDays })
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var steps = await PathStepsAsync(db, [.. rows.Select(r => r.reservation.PathId!.Value).Distinct()], ct);
        return [.. rows.Select(r =>
        {
            var reservation = r.reservation;
            var plan = steps.GetValueOrDefault(reservation.PathId!.Value) ?? [];
            var (start, end) = Hours(plan);
            return new MyReservationRow(
                reservation.Id,
                null,
                null,
                r.NamePl,
                r.Date,
                start ?? default,
                end ?? default,
                r.MeetingPoint ?? "",
                reservation.Kind,
                reservation.ParticipantsCount,
                reservation.GuardiansCount,
                reservation.InstitutionName,
                reservation.InstitutionAddress,
                reservation.GroupDescription,
                reservation.NeedsBusParking,
                reservation.Status,
                reservation.CancellationNote,
                r.Status == PathStatus.Cancelled,
                r.ChangeDeadlineDays,
                reservation.PathId,
                r.NameEn,
                plan);
        })];
    }

    private static async Task<Dictionary<int, IReadOnlyList<MyPathStep>>> PathStepsAsync(
        AppDbContext db, IReadOnlyCollection<int> pathIds, CancellationToken ct) =>
        (await (
            from link in db.Set<PathSlot>()
            join slot in db.Slots on link.SlotId equals slot.Id
            join offer in db.Offers on slot.OfferId equals offer.Id
            where pathIds.Contains(link.PathId) && (offer.Status == OfferStatus.Scheduled || offer.Status == OfferStatus.Completed)
            select new { link.PathId, offer.Id, offer.Title, slot.StartTime, slot.EndTime, Cancelled = slot.Status == SlotStatus.Cancelled })
            .ToListAsync(ct))
            .GroupBy(s => s.PathId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<MyPathStep>)[.. g.OrderBy(s => s.StartTime).ThenBy(s => s.EndTime)
                    .Select(s => new MyPathStep(s.Id, s.Title, s.StartTime, s.EndTime, s.Cancelled))]);

    private static (TimeOnly? Start, TimeOnly? End) Hours(IReadOnlyList<MyPathStep> plan)
    {
        var active = plan.Where(s => !s.IsCancelled).ToList();
        List<MyPathStep> held = active.Count > 0 ? active : [.. plan];
        return held.Count > 0 ? (held.Min(s => s.StartTime), held.Max(s => s.EndTime)) : (null, null);
    }

    public async Task<IReadOnlyList<MyWaitlistRow>> MyWaitlistAsync(string userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await (
            from entry in db.WaitlistEntries.AsNoTracking()
            join slot in db.Slots on entry.SlotId equals slot.Id
            join offer in db.Offers on slot.OfferId equals offer.Id
            join location in db.Locations on slot.LocationId equals location.Id
            join b in db.Buildings on location.BuildingId equals b.Id into buildings
            from building in buildings.DefaultIfEmpty()
            where entry.UserId == userId && entry.Status == WaitlistStatus.Waiting
            select new MyWaitlistRow(
                entry.Id,
                slot.Id,
                offer.Id,
                offer.Title,
                slot.Date,
                slot.StartTime,
                slot.EndTime,
                building != null ? building.Name + ", " + location.Name : location.Name,
                entry.ParticipantsCount + entry.GuardiansCount,
                db.WaitlistEntries.Count(other => other.SlotId == entry.SlotId && other.Status == WaitlistStatus.Waiting
                    && (other.CreatedAt < entry.CreatedAt || (other.CreatedAt == entry.CreatedAt && other.Id < entry.Id))) + 1))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PanelTermRow>> TermsAsync(int mainEventId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var terms = await TermQuery(db).Where(t => t.MainEventId == mainEventId).ToListAsync(ct);
        return [.. terms.Select(t => t.ToRow()).OrderBy(t => t.Date).ThenBy(t => t.StartTime).ThenBy(t => t.Title)];
    }

    public async Task<PanelTerm?> TermAsync(int slotId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await TermQuery(db).FirstOrDefaultAsync(t => t.SlotId == slotId, ct) is not { } term)
        {
            return null;
        }

        var paths = await (
            from link in db.Set<PathSlot>()
            join path in db.Paths on link.PathId equals path.Id
            where link.SlotId == slotId && (path.IsPublished || path.Status == PathStatus.Cancelled)
            orderby path.NamePl, path.Id
            select new PanelPathShare(path.Id, path.NamePl, path.NameEn, path.ReservedPlaces, path.Status == PathStatus.Cancelled))
            .ToListAsync(ct);

        return new PanelTerm(
            term.ToRow(), term.MainEventId, await ReservationsAsync(db, db.Reservations.Where(r => r.SlotId == slotId), ct), paths);
    }

    public async Task<IReadOnlyList<PanelPathRow>> PathsAsync(int mainEventId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var paths = await PathQuery(db).Where(p => p.MainEventId == mainEventId).ToListAsync(ct);
        var steps = await PathStepsAsync(db, [.. paths.Select(p => p.Id)], ct);
        return [.. paths.Select(p => p.ToRow(steps.GetValueOrDefault(p.Id) ?? []))
            .OrderBy(p => p.Date).ThenBy(p => p.StartTime).ThenBy(p => p.NamePl)];
    }

    public async Task<PanelPath?> PathAsync(int pathId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await PathQuery(db).FirstOrDefaultAsync(p => p.Id == pathId, ct) is not { } path)
        {
            return null;
        }

        var plan = (await PathStepsAsync(db, [pathId], ct)).GetValueOrDefault(pathId) ?? [];
        return new PanelPath(
            path.ToRow(plan), path.MainEventId, path.MeetingPoint, plan, await ReservationsAsync(db, db.Reservations.Where(r => r.PathId == pathId), ct));
    }

    public async Task<ReservationExport?> EventAsync(int mainEventId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var mainEvent = await db.Set<MainEvent>().AsNoTracking()
            .Where(m => m.Id == mainEventId)
            .Select(m => new { m.NamePl, m.NameEn })
            .FirstOrDefaultAsync(ct);
        if (mainEvent is null)
        {
            return null;
        }

        var terms = await TermsAsync(mainEventId, ct);
        var paths = await PathsAsync(mainEventId, ct);
        List<int?> slotIds = [.. terms.Select(t => (int?)t.SlotId)];
        List<int?> pathIds = [.. paths.Select(p => (int?)p.PathId)];
        var booked = await BookedAsync(db, db.Reservations.Where(r => slotIds.Contains(r.SlotId) || pathIds.Contains(r.PathId)), ct);
        var bySlot = booked.Where(b => b.SlotId is not null).ToLookup(b => b.SlotId!.Value, b => b.Row);
        var byPath = booked.Where(b => b.PathId is not null).ToLookup(b => b.PathId!.Value, b => b.Row);

        return new ReservationExport(
            mainEvent.NamePl,
            mainEvent.NameEn,
            [.. terms.Select(t => new TermReservations(t, [.. bySlot[t.SlotId]]))],
            [.. paths.Select(p => new PathReservations(p, [.. byPath[p.PathId]]))]);
    }

    private static IQueryable<PathData> PathQuery(AppDbContext db) =>
        from path in db.Paths.AsNoTracking()
        where path.IsPublished || path.Status == PathStatus.Cancelled
        select new PathData
        {
            Id = path.Id,
            MainEventId = path.MainEventId,
            NamePl = path.NamePl,
            NameEn = path.NameEn,
            Date = path.Date,
            MeetingPoint = path.MeetingPoint,
            Mode = path.Mode,
            Capacity = path.Capacity,
            ReservedPlaces = path.ReservedPlaces,
            IsCancelled = path.Status == PathStatus.Cancelled,
            ActiveReservations = db.Reservations.Count(r => r.PathId == path.Id && r.Status == ReservationStatus.Confirmed),
        };

    private static async Task<IReadOnlyList<PanelReservationRow>> ReservationsAsync(
        AppDbContext db, IQueryable<Reservation> chosen, CancellationToken ct) =>
        [.. (await BookedAsync(db, chosen, ct)).Select(b => b.Row)];

    private static async Task<List<Booked>> BookedAsync(AppDbContext db, IQueryable<Reservation> chosen, CancellationToken ct) =>
        await (
            from reservation in chosen.AsNoTracking()
            join a in db.Accounts on reservation.UserId equals a.Id into accounts
            from account in accounts.DefaultIfEmpty()
            join u in db.Users on reservation.UserId equals u.Id into users
            from user in users.DefaultIfEmpty()
            orderby reservation.CreatedAt, reservation.Id
            select new Booked(reservation.SlotId, reservation.PathId, new PanelReservationRow(
                reservation.Id,
                account != null ? account.FirstName + " " + account.LastName : null,
                user != null ? user.Email : null,
                reservation.Kind,
                reservation.ParticipantsCount,
                reservation.GuardiansCount,
                reservation.InstitutionName,
                reservation.InstitutionAddress,
                reservation.GroupDescription,
                reservation.NeedsBusParking,
                reservation.Status,
                reservation.CreatedAt,
                reservation.CancellationNote)))
            .ToListAsync(ct);

    private sealed record Booked(int? SlotId, int? PathId, PanelReservationRow Row);

    private static IQueryable<TermData> TermQuery(AppDbContext db) =>
        from slot in db.Slots.AsNoTracking()
        join offer in db.Offers on slot.OfferId equals offer.Id
        join location in db.Locations on slot.LocationId equals location.Id
        join b in db.Buildings on location.BuildingId equals b.Id into buildings
        from building in buildings.DefaultIfEmpty()
        where offer.Status == OfferStatus.Scheduled || offer.Status == OfferStatus.Completed || offer.Status == OfferStatus.Cancelled
        select new TermData
        {
            MainEventId = offer.MainEventId,
            SlotId = slot.Id,
            OfferId = offer.Id,
            Title = offer.Title,
            Date = slot.Date,
            StartTime = slot.StartTime,
            EndTime = slot.EndTime,
            Place = building != null ? building.Name + ", " + location.Name : location.Name,
            Capacity = slot.Capacity,
            ReservedPlaces = slot.ReservedPlaces,
            AllowedKinds = slot.AllowedKinds,
            IsCancelled = slot.Status == SlotStatus.Cancelled,
            ActiveReservations = db.Reservations.Count(r => r.SlotId == slot.Id && r.Status == ReservationStatus.Confirmed),
        };

    private sealed class TermData
    {
        public int MainEventId { get; init; }
        public int SlotId { get; init; }
        public int OfferId { get; init; }
        public string Title { get; init; } = string.Empty;
        public DateOnly Date { get; init; }
        public TimeOnly StartTime { get; init; }
        public TimeOnly EndTime { get; init; }
        public string Place { get; init; } = string.Empty;
        public int? Capacity { get; init; }
        public int ReservedPlaces { get; init; }
        public ReservationKinds AllowedKinds { get; init; }
        public bool IsCancelled { get; init; }
        public int ActiveReservations { get; init; }

        public PanelTermRow ToRow() => new(
            SlotId, OfferId, Title, Date, StartTime, EndTime, Place, Capacity, ReservedPlaces, AllowedKinds, IsCancelled, ActiveReservations);
    }

    private sealed class PathData
    {
        public int Id { get; init; }
        public int MainEventId { get; init; }
        public string NamePl { get; init; } = string.Empty;
        public string? NameEn { get; init; }
        public DateOnly Date { get; init; }
        public string? MeetingPoint { get; init; }
        public PathMode Mode { get; init; }
        public int? Capacity { get; init; }
        public int ReservedPlaces { get; init; }
        public bool IsCancelled { get; init; }
        public int ActiveReservations { get; init; }

        public PanelPathRow ToRow(IReadOnlyList<MyPathStep> plan)
        {
            var (start, end) = Hours(plan);
            return new(Id, NamePl, NameEn, Date, start, end, Mode, Capacity, ReservedPlaces, IsCancelled, ActiveReservations);
        }
    }
}