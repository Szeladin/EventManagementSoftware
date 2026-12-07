using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Infrastructure.Offers;

internal sealed record OfferRead(Offer Offer, Edition Edition, OfferDetails Details);

internal static class OfferReader
{
    public static async Task<OfferRead?> ReadAsync(
        AppDbContext db, Expression<Func<Offer, bool>> where, DateOnly today, CancellationToken ct)
    {
        var offer = await db.Offers
            .Include(o => o.Leaders)
            .Include(o => o.Equipment)
            .Include(o => o.History)
            .Include(o => o.Comments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(where, ct);
        if (offer is null)
        {
            return null;
        }

        var edition = await EditionOfAsync(db, offer.MainEventId, ct);
        var mainEvent = edition.MainEvents.First(m => m.Id == offer.MainEventId);
        var latest = await db.OfferChangeRequests.AsNoTracking()
            .Where(r => r.OfferId == offer.Id && r.Status != OfferChangeStatus.Withdrawn)
            .OrderByDescending(r => r.Id)
            .FirstOrDefaultAsync(ct);
        var commenters = offer.Comments.Select(c => c.AuthorId).OfType<string>().Distinct().ToList();
        var names = await db.Accounts.AsNoTracking()
            .Where(a => commenters.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => $"{a.FirstName} {a.LastName}".Trim(), ct);

        var details = new OfferDetails(
            offer.Id,
            offer.Status,
            db.RowVersionOf(offer),
            new OfferContent(
                offer.MainEventId,
                offer.ActivityTypeId,
                offer.UnitId,
                offer.ScienceFieldId,
                offer.TargetGroupId,
                offer.Title,
                offer.Description,
                offer.DurationMinutes,
                offer.Repetitions,
                offer.MaxParticipants,
                offer.PreferredLocationId,
                offer.MaterialsNote,
                offer.ImageId),
            [.. offer.Leaders.OrderBy(l => l.Id).Select(l => new OfferLeaderData(l.Id, l.FirstName, l.LastName, l.Email))],
            [.. offer.Equipment.OrderBy(e => e.EquipmentTypeId).Select(e => new OfferEquipmentData(e.EquipmentTypeId, e.Quantity))],
            edition.Id,
            edition.NamePl,
            edition.NameEn,
            mainEvent.NamePl,
            mainEvent.NameEn,
            offer.IsEditable,
            offer.CanSubmit,
            offer.CanWithdraw,
            edition.AcceptsOffers(today),
            offer.DecisionNote,
            offer.CreatedAt,
            offer.SubmittedAt,
            [.. offer.History.OrderBy(h => h.At).ThenBy(h => h.Id)
                .Select(h => new OfferHistoryItem(
                    h.At, h.Action, h.ChangedFields ?? [], h.Note, h.UserId, h.UserId is not null && h.UserId == offer.AuthorId && h.IsReview))],
            offer.AcceptsChangeRequests,
            mainEvent.EndDate < today,
            latest is { IsPending: true }
                ? new OfferChangeView(latest.UpdatedAt, offer.ChangedFields(latest.Proposed), latest.Proposed)
                : null,
            latest is { IsPending: false, DecidedAt: DateTimeOffset decidedAt }
                ? new OfferLastChange(latest.Status == OfferChangeStatus.Accepted, latest.DecisionNote, decidedAt)
                : null,
            [.. offer.Comments.OrderBy(c => c.CreatedAt).ThenBy(c => c.Id).Select(c => new OfferCommentItem(
                c.Id,
                c.AuthorId,
                c.AuthorId is null ? null : names.GetValueOrDefault(c.AuthorId),
                c.AuthorId is not null && c.AuthorId == offer.AuthorId,
                c.Content,
                c.CreatedAt))],
            offer.Status is OfferStatus.Scheduled or OfferStatus.Completed ? await TermsAsync(db, offer.Id, ct) : []);
        return new OfferRead(offer, edition, details);
    }

    public static async Task<IReadOnlyList<TermLine>> TermsAsync(AppDbContext db, int offerId, CancellationToken ct) =>
    await (
        from slot in db.Slots.AsNoTracking()
        join location in db.Locations on slot.LocationId equals location.Id
        join b in db.Buildings on location.BuildingId equals b.Id into buildings
        from building in buildings.DefaultIfEmpty()
        where slot.OfferId == offerId
        orderby slot.Date, slot.StartTime, slot.Id
        select new TermLine(
            slot.Date,
            slot.StartTime,
            slot.EndTime,
            building != null ? building.Name + ", " + location.Name : location.Name,
            slot.Status == SlotStatus.Cancelled))
        .ToListAsync(ct);

    public static Task<Edition> EditionOfAsync(AppDbContext db, int mainEventId, CancellationToken ct) =>
        db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .FirstAsync(e => e.MainEvents.Any(m => m.Id == mainEventId), ct);
}