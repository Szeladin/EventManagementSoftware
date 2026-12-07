using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Offers;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Offers;

public sealed class OfferQueries(IDbContextFactory<AppDbContext> factory) : IOfferQueries
{
    public async Task<IReadOnlyList<MyOfferListItem>> ListMineAsync(string authorId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await (
            from offer in db.Offers.AsNoTracking()
            join mainEvent in db.Set<MainEvent>() on offer.MainEventId equals mainEvent.Id
            join edition in db.Editions on mainEvent.EditionId equals edition.Id
            where offer.AuthorId == authorId
            orderby offer.UpdatedAt descending, offer.Id descending
            select new MyOfferListItem(
                offer.Id,
                offer.Title,
                offer.Status,
                edition.NamePl,
                edition.NameEn,
                mainEvent.NamePl,
                mainEvent.NameEn,
                offer.UpdatedAt,
                offer.SubmittedAt,
                db.OfferChangeRequests.Any(r => r.OfferId == offer.Id && r.Status == OfferChangeStatus.Pending)))
            .ToListAsync(ct);
    }

    public async Task<bool> SubmissionOpenAsync(DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return (await AcceptingAsync(db, today, ct)).Count > 0;
    }

    public async Task<OfferDetails?> GetMineAsync(int id, string authorId, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return (await OfferReader.ReadAsync(db, o => o.Id == id && o.AuthorId == authorId, today, ct))?.Details;
    }

    public async Task<OfferFormOptions> FormOptionsAsync(int? offerId, string authorId, DateOnly today, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var offer = offerId is int id
            ? await db.Offers.AsNoTracking().Include(o => o.Equipment).FirstOrDefaultAsync(o => o.Id == id && o.AuthorId == authorId, ct)
            : null;

        var editions = await AcceptingAsync(db, today, ct);
        if (offer is not null)
        {
            var own = editions.FirstOrDefault(e => e.MainEvents.Any(m => m.Id == offer.MainEventId))
                ?? await OfferReader.EditionOfAsync(db, offer.MainEventId, ct);
            editions = offer.Status == OfferStatus.Draft ? [.. editions.Where(e => e.Id != own.Id), own] : [own];
        }

        var editionIds = editions.Select(e => e.Id).ToList();
        var typeId = offer?.ActivityTypeId;
        var locationId = offer?.PreferredLocationId;
        var equipmentIds = offer?.Equipment.Select(e => e.EquipmentTypeId).ToList() ?? [];

        var activityTypes = await db.ActivityTypes.AsNoTracking()
            .Where(t => t.IsActive || t.Id == typeId)
            .OrderBy(t => t.SortOrder).ThenBy(t => t.NamePl)
            .Select(t => new ActivityTypeOption(t.Id, t.NamePl, t.NameEn, t.HasSchedule, t.HasParticipantLimit))
            .ToListAsync(ct);

        var rooms = await (
            from location in db.Locations.AsNoTracking()
            join building in db.Buildings on location.BuildingId equals building.Id
            where (location.IsActive && building.IsActive) || location.Id == locationId
            orderby building.Name, location.Name
            select new LocationOption(location.Id, location.Name, building.Name, null, location.Capacity))
            .ToListAsync(ct);

        var temporary = await db.Locations.AsNoTracking()
            .Where(l => l.EditionId != null && editionIds.Contains(l.EditionId.Value) && (l.IsActive || l.Id == locationId))
            .OrderBy(l => l.Name)
            .Select(l => new LocationOption(l.Id, l.Name, null, l.EditionId, l.Capacity))
            .ToListAsync(ct);

        return new OfferFormOptions(
            [.. editions.OrderBy(e => e.StartDate).ThenBy(e => e.Id).Select(e => new OfferEditionOption(
                e.Id,
                e.NamePl,
                e.NameEn,
                e.Window(TimeWindowKind.OfferSubmission)?.ClosesOn,
                [.. e.MainEvents.OrderBy(m => m.StartDate).ThenBy(m => m.NamePl).Select(m => new NamedOption(m.Id, m.NamePl, m.NameEn))]))],
            activityTypes,
            await OptionsAsync(db.Units, offer?.UnitId, [], ct),
            await OptionsAsync(db.ScienceFields, offer?.ScienceFieldId, [], ct),
            await OptionsAsync(db.TargetGroups, offer?.TargetGroupId, [], ct),
            await OptionsAsync(db.EquipmentTypes, null, equipmentIds, ct),
            [.. rooms, .. temporary]);
    }

    private static async Task<List<Edition>> AcceptingAsync(AppDbContext db, DateOnly today, CancellationToken ct)
    {
        var published = await db.Editions.AsNoTracking()
            .Include(e => e.MainEvents)
            .Include(e => e.TimeWindows)
            .AsSplitQuery()
            .Where(e => e.IsPublished)
            .ToListAsync(ct);
        return [.. published.Where(e => e.AcceptsOffers(today))];
    }

    private static async Task<IReadOnlyList<NamedOption>> OptionsAsync<T>(
        IQueryable<T> entries, int? selectedId, List<int> selectedIds, CancellationToken ct)
        where T : DictionaryEntry =>
        await entries.AsNoTracking()
            .Where(e => e.IsActive || e.Id == selectedId || selectedIds.Contains(e.Id))
            .OrderBy(e => e.SortOrder).ThenBy(e => e.NamePl)
            .Select(e => new NamedOption(e.Id, e.NamePl, e.NameEn))
            .ToListAsync(ct);
}