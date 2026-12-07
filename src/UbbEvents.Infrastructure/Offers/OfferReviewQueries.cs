using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using System.Linq.Expressions;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Infrastructure.Offers;

public sealed class OfferReviewQueries(IDbContextFactory<AppDbContext> factory, IOfferQueries offers) : IOfferReviewQueries
{
    public async Task<OfferReviewPage> ListAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, int skip, int take, DateOnly today,
        CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = Filtered(db, Visible(db, access), access, userId, filter, today);
        var total = await query.CountAsync(ct);

        var items = await (
            from r in Sorted(query, filter.Sort).Skip(skip).Take(take)
            join edition in db.Editions on r.MainEvent.EditionId equals edition.Id
            join u in db.Units on r.Offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            join t in db.ActivityTypes on r.Offer.ActivityTypeId equals t.Id into types
            from type in types.DefaultIfEmpty()
            join a in db.Accounts on r.Offer.AuthorId equals a.Id into authors
            from author in authors.DefaultIfEmpty()
            select new OfferReviewListItem(
                r.Offer.Id,
                r.Offer.Title,
                r.Offer.Status,
                r.Offer.Recommendation,
                r.Offer.ChangedAfterRecommendation,
                r.Offer.UnitId != null,
                edition.NamePl,
                edition.NameEn,
                r.MainEvent.NamePl,
                r.MainEvent.NameEn,
                unit != null ? unit.NamePl : null,
                unit != null ? unit.NameEn : null,
                type != null ? type.NamePl : null,
                type != null ? type.NameEn : null,
                author != null ? author.FirstName + " " + author.LastName : null,
                r.Offer.SubmittedAt,
                r.Offer.UpdatedAt,
                db.OfferChangeRequests.Any(c => c.OfferId == r.Offer.Id && c.Status == OfferChangeStatus.Pending),
                r.Offer.AuthorId != null && db.Set<OfferComment>()
                    .Where(c => c.OfferId == r.Offer.Id)
                    .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
                    .Select(c => c.AuthorId)
                    .FirstOrDefault() == r.Offer.AuthorId))
            .ToListAsync(ct);

        return new OfferReviewPage(items, total);
    }

    public async Task<OfferExport> ExportAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = Sorted(Filtered(db, Visible(db, access), access, userId, filter, today), filter.Sort);
        var offers = await (
            from r in query
            join edition in db.Editions on r.MainEvent.EditionId equals edition.Id
            join u in db.Units on r.Offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            join t in db.ActivityTypes on r.Offer.ActivityTypeId equals t.Id into types
            from type in types.DefaultIfEmpty()
            join f in db.ScienceFields on r.Offer.ScienceFieldId equals f.Id into fields
            from field in fields.DefaultIfEmpty()
            join g in db.TargetGroups on r.Offer.TargetGroupId equals g.Id into groups
            from targetGroup in groups.DefaultIfEmpty()
            join a in db.Accounts on r.Offer.AuthorId equals a.Id into authors
            from author in authors.DefaultIfEmpty()
            join au in db.Users on r.Offer.AuthorId equals au.Id into users
            from user in users.DefaultIfEmpty()
            select new OfferExportRow(
                r.Offer.Id,
                r.Offer.Title,
                r.Offer.Status,
                r.Offer.Recommendation,
                edition.NamePl,
                edition.NameEn,
                r.MainEvent.NamePl,
                r.MainEvent.NameEn,
                unit != null ? unit.NamePl : null,
                unit != null ? unit.NameEn : null,
                type != null ? type.NamePl : null,
                type != null ? type.NameEn : null,
                field != null ? field.NamePl : null,
                field != null ? field.NameEn : null,
                targetGroup != null ? targetGroup.NamePl : null,
                targetGroup != null ? targetGroup.NameEn : null,
                r.Offer.DurationMinutes,
                r.Offer.Repetitions,
                r.Offer.MaxParticipants,
                author != null ? author.FirstName + " " + author.LastName : null,
                user != null ? user.Email : null,
                r.Offer.SubmittedAt,
                r.Offer.UpdatedAt))
            .ToListAsync(ct);

        var ids = offers.Select(o => o.Id).ToList();
        var titles = offers.ToDictionary(o => o.Id, o => o.Title);
        var leaders = await db.Set<OfferLeader>().AsNoTracking()
            .Where(l => ids.Contains(l.OfferId))
            .Select(l => new { l.OfferId, l.Id, l.FirstName, l.LastName, l.Email })
            .ToListAsync(ct);
        var order = ids.Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index);
        return new OfferExport(
            offers,
            [.. leaders.OrderBy(l => order[l.OfferId]).ThenBy(l => l.Id)
                .Select(l => new OfferLeaderExportRow(l.OfferId, titles[l.OfferId], l.FirstName, l.LastName, l.Email))]);
    }

    public async Task<EquipmentExport> EquipmentAsync(
        OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today, CancellationToken ct = default)
    {
        OfferStatus[] statuses = [OfferStatus.Accepted, OfferStatus.Scheduled, OfferStatus.Completed];
        await using var db = await factory.CreateDbContextAsync(ct);
        var offers = await (
            from r in Filtered(db, Visible(db, access), access, userId, filter, today)
            where statuses.Contains(r.Offer.Status)
            join u in db.Units on r.Offer.UnitId equals u.Id into units
            from unit in units.DefaultIfEmpty()
            select new
            {
                r.Offer.Id,
                r.Offer.Title,
                r.Offer.Status,
                r.Offer.MaterialsNote,
                MainEventPl = r.MainEvent.NamePl,
                MainEventEn = r.MainEvent.NameEn,
                UnitPl = unit != null ? unit.NamePl : null,
                UnitEn = unit != null ? unit.NameEn : null,
            })
            .ToListAsync(ct);

        var ids = offers.Select(o => o.Id).ToList();
        var equipment = await (
            from item in db.Set<OfferEquipment>().AsNoTracking()
            join type in db.EquipmentTypes on item.EquipmentTypeId equals type.Id
            where ids.Contains(item.OfferId)
            select new { item.OfferId, type.NamePl, type.NameEn, item.Quantity })
            .ToListAsync(ct);
        var byOffer = equipment.ToLookup(e => e.OfferId);

        var items = new List<EquipmentOfferRow>();
        foreach (var offer in offers.OrderBy(o => o.MainEventPl).ThenBy(o => o.Title).ThenBy(o => o.Id))
        {
            var rows = byOffer[offer.Id].OrderBy(e => e.NamePl).ToList();
            if (rows.Count == 0 && string.IsNullOrWhiteSpace(offer.MaterialsNote))
            {
                continue;
            }

            EquipmentOfferRow Row(string? namePl, string? nameEn, int? quantity) => new(
                offer.Id, offer.Title, offer.Status, offer.MainEventPl, offer.MainEventEn, offer.UnitPl, offer.UnitEn,
                namePl, nameEn, quantity, offer.MaterialsNote);
            items.AddRange(rows.Count == 0 ? [Row(null, null, null)] : rows.Select(e => Row(e.NamePl, e.NameEn, e.Quantity)));
        }

        var events = offers.ToDictionary(o => o.Id, o => (o.MainEventPl, o.MainEventEn));
        var totals = equipment
            .GroupBy(e => (Event: events[e.OfferId], e.NamePl, e.NameEn))
            .Select(g => new EquipmentTotalRow(
                g.Key.Event.MainEventPl, g.Key.Event.MainEventEn, g.Key.NamePl, g.Key.NameEn, g.Sum(e => e.Quantity), g.Select(e => e.OfferId).Distinct().Count()))
            .OrderBy(t => t.MainEventNamePl).ThenBy(t => t.EquipmentNamePl)
            .ToList();
        return new EquipmentExport(totals, items);
    }

    private static IOrderedQueryable<ReviewRow> Sorted(IQueryable<ReviewRow> query, OfferSort sort) => sort switch
    {
        OfferSort.OldestFirst => query.OrderBy(r => r.Offer.SubmittedAt).ThenBy(r => r.Offer.Id),
        OfferSort.Title => query.OrderBy(r => r.Offer.Title).ThenBy(r => r.Offer.Id),
        _ => query.OrderByDescending(r => r.Offer.SubmittedAt).ThenByDescending(r => r.Offer.Id),
    };

    public async Task<OfferReviewOptions> OptionsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return new OfferReviewOptions(
            await db.Editions.AsNoTracking()
                .OrderByDescending(e => e.StartDate).ThenByDescending(e => e.Id)
                .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
                .ToListAsync(ct),
            await NamesAsync(db.Units, ct),
            await NamesAsync(db.ActivityTypes, ct),
            await db.Set<MainEvent>().AsNoTracking()
                .OrderBy(m => m.StartDate).ThenBy(m => m.NamePl).ThenBy(m => m.Id)
                .Select(m => new ReviewEventOption(m.Id, m.EditionId, m.NamePl, m.NameEn))
                .ToListAsync(ct));
    }

    public async Task<OfferUsage> UsageAsync(
        OfferReviewAccess access, string userId, UsageTarget target, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var used = Using(db, target);
        var reviewed = Visible(db, access).Select(r => r.Offer.Id);
        var visible = used.Where(o => o.AuthorId == userId || reviewed.Contains(o.Id));
        var total = await used.CountAsync(ct);
        var shown = await visible.CountAsync(ct);

        var offers = await (
            from offer in visible
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            orderby edition.StartDate descending, edition.Id, offer.Title, offer.Id
            select new
            {
                offer.Id,
                offer.Title,
                offer.Status,
                edition.NamePl,
                edition.NameEn,
                InReview = reviewed.Contains(offer.Id),
            })
            .Take(OfferUsage.MaxOffers)
            .ToListAsync(ct);

        var slots = db.Slots.AsNoTracking().Where(s => target.Kind == null && s.LocationId == target.Id);
        var ids = offers.Select(o => o.Id).ToList();
        var terms = (await slots
                .Where(s => ids.Contains(s.OfferId))
                .OrderBy(s => s.Date).ThenBy(s => s.StartTime)
                .Select(s => new { s.OfferId, s.Date, s.StartTime, s.EndTime, s.Status })
                .ToListAsync(ct))
            .ToLookup(s => s.OfferId, s => new UsageTerm(s.Date, s.StartTime, s.EndTime, s.Status == SlotStatus.Cancelled));

        return new OfferUsage(
            [.. offers.Select(o => new UsageOffer(o.Id, o.Title, o.Status, o.NamePl, o.NameEn, o.InReview, [.. terms[o.Id]]))],
            shown - offers.Count,
            total - shown,
            await slots.CountAsync(ct),
            target.Kind == DictionaryKind.Unit ? await db.CoordinatorScopes.CountAsync(s => s.UnitId == target.Id, ct) : 0);
    }

    private static IQueryable<Offer> Using(AppDbContext db, UsageTarget target)
    {
        var offers = db.Offers.AsNoTracking();
        var id = target.Id;
        return target.Kind switch
        {
            DictionaryKind.Unit => offers.Where(o => o.UnitId == id),
            DictionaryKind.ScienceField => offers.Where(o => o.ScienceFieldId == id),
            DictionaryKind.ActivityType => offers.Where(o => o.ActivityTypeId == id),
            DictionaryKind.TargetGroup => offers.Where(o => o.TargetGroupId == id),
            DictionaryKind.EquipmentType => offers.Where(o => o.Equipment.Any(e => e.EquipmentTypeId == id)),
            _ => offers.Where(o => o.PreferredLocationId == id || db.Slots.Any(s => s.OfferId == o.Id && s.LocationId == id)),
        };
    }

    public async Task<OfferReviewDetails?> GetAsync(int id, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        if (await OfferReader.ReadAsync(db, o => o.Id == id, today, ct) is not { } read)
        {
            return null;
        }

        var offer = read.Offer;
        var ids = offer.History.Select(h => h.UserId)
            .Append(offer.AuthorId).Append(offer.RecommendedById).Append(offer.DecidedById)
            .OfType<string>().Distinct().ToList();
        var people = await (
            from user in db.Users.AsNoTracking()
            join account in db.Accounts.AsNoTracking() on user.Id equals account.Id
            where ids.Contains(user.Id)
            select new { user.Id, account.FirstName, account.LastName, user.Email })
            .ToListAsync(ct);
        var author = people.FirstOrDefault(p => p.Id == offer.AuthorId);
        var approval = read.Edition.Window(TimeWindowKind.Approval);

        return new OfferReviewDetails(
            read.Details,
            offer.AuthorId,
            author is null ? null : $"{author.FirstName} {author.LastName}".Trim(),
            author?.Email,
            offer.Recommendation,
            offer.RecommendationNote,
            offer.RecommendedById,
            offer.RecommendedAt,
            offer.ChangedAfterRecommendation,
            offer.DecidedById,
            offer.DecidedAt,
            read.Edition.WindowState(TimeWindowKind.Approval, today),
            approval?.OpensOn,
            approval?.ClosesOn,
            people.ToDictionary(p => p.Id, p => $"{p.FirstName} {p.LastName}".Trim()),
            await offers.FormOptionsAsync(offer.Id, offer.AuthorId ?? string.Empty, today, ct),
            read.Details.PendingChange is { } change ? await ImpactAsync(db, offer.Id, change, today, ct) : null);
    }

    private static async Task<OfferChangeImpact> ImpactAsync(
        AppDbContext db, int offerId, OfferChangeView change, DateOnly today, CancellationToken ct)
    {
        var slots = await db.Slots.AsNoTracking()
            .Where(s => s.OfferId == offerId)
            .Select(s => new { s.Id, s.Status, s.Date, s.ReservedPlaces })
            .ToListAsync(ct);
        var active = slots.Where(s => s.Status == SlotStatus.Active).ToList();
        var upcoming = active.Where(s => s.Date >= today).Select(s => s.Id).ToList();
        var toMove = change.Fields.Contains(OfferFields.DurationMinutes) ? upcoming.Count : 0;
        var reservations = 0;
        if (toMove > 0)
        {
            reservations = await db.Reservations.CountAsync(
                r => r.Status == ReservationStatus.Confirmed
                    && ((r.SlotId != null && upcoming.Contains(r.SlotId.Value))
                        || (r.PathId != null && db.Paths.Any(p => p.Id == r.PathId && p.Status == PathStatus.Active)
                            && db.Set<PathSlot>().Any(l => l.PathId == r.PathId && upcoming.Contains(l.SlotId)))),
                ct);
        }

        var overLimit = change.Fields.Contains(OfferFields.MaxParticipants) && change.Proposed.MaxParticipants is int limit
            ? active.Count(s => s.ReservedPlaces > limit)
            : 0;
        return new OfferChangeImpact(slots.Count, toMove, reservations, overLimit);
    }

    private static IQueryable<ReviewRow> Visible(AppDbContext db, OfferReviewAccess access)
    {
        var rows =
            from offer in db.Offers.AsNoTracking()
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            where offer.Status != OfferStatus.Draft
            select new ReviewRow { Offer = offer, MainEvent = mainEvent };
        return access.SeesEverything ? rows : rows.Where(Or(MayDecide(access), MayRecommend(access)));
    }

    private static Expression<Func<ReviewRow, bool>> MayDecide(OfferReviewAccess access)
    {
        if (access.DecidesEverywhere)
        {
            return r => true;
        }

        var mainEvents = access.DecidedMainEvents.ToList();
        return r => mainEvents.Contains(r.Offer.MainEventId);
    }

    private static Expression<Func<ReviewRow, bool>> MayRecommend(OfferReviewAccess access)
    {
        if (access.RecommendsEverywhere)
        {
            return r => r.Offer.UnitId != null;
        }

        Expression<Func<ReviewRow, bool>> allowed = r => false;
        foreach (var edition in access.RecommendedUnits.GroupBy(u => u.EditionId))
        {
            var editionId = edition.Key;
            var unitIds = edition.Select(u => u.UnitId).ToList();
            allowed = Or(allowed, r => r.MainEvent.EditionId == editionId
                && r.Offer.UnitId != null && unitIds.Contains(r.Offer.UnitId.Value));
        }

        return allowed;
    }

    private static Expression<Func<ReviewRow, bool>> Or(
        Expression<Func<ReviewRow, bool>> left, Expression<Func<ReviewRow, bool>> right)
    {
        var body = new ParameterSwap(right.Parameters[0], left.Parameters[0]).Visit(right.Body);
        return Expression.Lambda<Func<ReviewRow, bool>>(Expression.OrElse(left.Body, body), left.Parameters);
    }

    private static IQueryable<ReviewRow> Filtered(
        AppDbContext db, IQueryable<ReviewRow> query, OfferReviewAccess access, string userId, OfferReviewFilter filter, DateOnly today)
    {
        if (filter.Ids is { Count: > 0 } ids)
        {
            query = query.Where(r => ids.Contains(r.Offer.Id));
        }

        if (!filter.AllEditions && filter.EditionId is null && filter.MainEventId is null)
        {
            query = query.Where(r => db.Editions.Any(e => e.Id == r.MainEvent.EditionId && e.EndDate >= today));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(r => r.Offer.Title.Contains(term));
        }

        if (filter.EditionId is int editionId)
        {
            query = query.Where(r => r.MainEvent.EditionId == editionId);
        }

        if (filter.MainEventId is int mainEventId)
        {
            query = query.Where(r => r.Offer.MainEventId == mainEventId);
        }

        if (filter.UnitId is int unitId)
        {
            query = query.Where(r => r.Offer.UnitId == unitId);
        }

        if (filter.ActivityTypeId is int typeId)
        {
            query = query.Where(r => r.Offer.ActivityTypeId == typeId);
        }

        if (filter.Status is OfferStatus status)
        {
            query = query.Where(r => r.Offer.Status == status);
        }

        if (filter.Recommendation is OfferRecommendation recommendation)
        {
            query = query.Where(r => r.Offer.Recommendation == recommendation);
        }

        var reviewsOwn = access.ReviewsOwn;
        return filter.Worklist switch
        {
            OfferWorklist.ToRecommend => query.Where(r =>
                r.Offer.Status == OfferStatus.Submitted
                && r.Offer.UnitId != null
                && r.Offer.Recommendation == OfferRecommendation.None
                && (reviewsOwn || r.Offer.AuthorId != userId)).Where(MayRecommend(access)),
            OfferWorklist.ToDecide => query.Where(r =>
                r.Offer.Status == OfferStatus.Submitted
                && (reviewsOwn || r.Offer.AuthorId != userId)).Where(MayDecide(access)),
            OfferWorklist.AwaitingReply => query.Where(r =>
                r.Offer.AuthorId != null
                && db.Set<OfferComment>()
                    .Where(c => c.OfferId == r.Offer.Id)
                    .OrderByDescending(c => c.CreatedAt).ThenByDescending(c => c.Id)
                    .Select(c => c.AuthorId)
                    .FirstOrDefault() == r.Offer.AuthorId),
            OfferWorklist.ChangeRequests => query.Where(r =>
                (reviewsOwn || r.Offer.AuthorId != userId)
                && db.OfferChangeRequests.Any(c => c.OfferId == r.Offer.Id && c.Status == OfferChangeStatus.Pending))
                .Where(MayDecide(access)),
            _ => query,
        };
    }

    private static async Task<IReadOnlyList<NamedOption>> NamesAsync<T>(IQueryable<T> entries, CancellationToken ct)
        where T : DictionaryEntry =>
        await entries.AsNoTracking()
            .OrderBy(e => e.SortOrder).ThenBy(e => e.NamePl)
            .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
            .ToListAsync(ct);

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private sealed class ReviewRow
    {
        public required Offer Offer { get; init; }
        public required MainEvent MainEvent { get; init; }
    }
}