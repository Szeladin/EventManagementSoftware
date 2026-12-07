using UbbEvents.Application.Common;
using UbbEvents.Application.Images;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

internal sealed record AppliedOffer(Offer Offer, Edition Edition);

internal static class OfferForm
{
    public static async Task<Result<AppliedOffer>> ApplyAsync(
        IUnitOfWork work, OfferInput input, string userId, bool submit, TimeProvider time, CancellationToken ct)
    {
        Offer? offer = null;
        if (input.Id is int id)
        {
            offer = await work.Offers.FindMineAsync(id, userId, ct);
            if (offer is null)
            {
                return Result.Fail<AppliedOffer>(AppErrors.NotFound);
            }

            if (!work.Offers.TrySetVersion(offer, input.RowVersion))
            {
                return Result.Fail<AppliedOffer>(AppErrors.Concurrency);
            }
        }

        var content = input.Content;
        if (await work.Editions.FindByMainEventAsync(content.MainEventId, ct) is not { } edition)
        {
            return Result.Fail<AppliedOffer>(AppErrors.OptionUnavailable);
        }

        if (!WindowAllows(offer, edition, content.MainEventId, submit, time.Today()))
        {
            return Result.Fail<AppliedOffer>(AppErrors.OfferWindowClosed);
        }

        var type = content.ActivityTypeId is int typeId
            ? await work.Dictionaries.FindAsync(DictionaryKind.ActivityType, typeId, ct) as ActivityType
            : null;
        if (!await OptionsAvailableAsync(work, offer, content, input.Equipment, type, edition, ct))
        {
            return Result.Fail<AppliedOffer>(AppErrors.OptionUnavailable);
        }
        var image = await ImageAttachment.UseAsync(work, content.ImageId, offer?.ImageId, ImageOwner.Offer, userId, ct);
        if (!image.Succeeded)
        {
            return Result.Fail<AppliedOffer>(image.Error!);
        }
        var now = time.GetUtcNow();
        var applied = Result.Try(() =>
        {
            if (offer is null)
            {
                offer = Offer.Create(userId, content, type, input.Leaders, input.Equipment, now);
                work.Offers.Add(offer);
            }
            else
            {
                offer.Update(content, type, input.Leaders, input.Equipment, userId, now);
            }

            if (submit)
            {
                offer.Submit(type, userId, now);
            }
        });
        return applied.Succeeded ? Result.Ok(new AppliedOffer(offer!, edition)) : Result.Fail<AppliedOffer>(applied.Error!);
    }

    private static bool WindowAllows(Offer? offer, Edition edition, int mainEventId, bool submit, DateOnly today)
    {
        var open = edition.AcceptsOffers(today);
        if (offer is null)
        {
            return open;
        }

        var draft = offer.Status == OfferStatus.Draft;
        if (submit && draft && !open)
        {
            return false;
        }

        return offer.MainEventId == mainEventId || edition.MainEvents.Any(m => m.Id == offer.MainEventId) || (draft && open);
    }

    public static async Task<bool> OptionsAvailableAsync(
        IUnitOfWork work,
        Offer? offer,
        OfferContent content,
        IReadOnlyList<OfferEquipmentData> equipment,
        ActivityType? type,
        Edition edition,
        CancellationToken ct)
    {
        if (content.ActivityTypeId is not null && (type is null || (!type.IsActive && offer?.ActivityTypeId != type.Id)))
        {
            return false;
        }

        if (!await ActiveAsync(work, DictionaryKind.Unit, content.UnitId, offer?.UnitId, ct)
            || !await ActiveAsync(work, DictionaryKind.ScienceField, content.ScienceFieldId, offer?.ScienceFieldId, ct)
            || !await ActiveAsync(work, DictionaryKind.TargetGroup, content.TargetGroupId, offer?.TargetGroupId, ct))
        {
            return false;
        }

        var sameEdition = offer is not null && edition.MainEvents.Any(m => m.Id == offer.MainEventId);
        var currentLocationId = sameEdition ? offer!.PreferredLocationId : null;
        if (content.PreferredLocationId is int locationId && locationId != currentLocationId
            && !await LocationAvailableAsync(work, locationId, edition.Id, ct))
        {
            return false;
        }

        var current = offer?.Equipment.Select(e => e.EquipmentTypeId).ToList() ?? [];
        foreach (var added in equipment.Select(e => e.EquipmentTypeId).Except(current))
        {
            if (!await ActiveAsync(work, DictionaryKind.EquipmentType, added, null, ct))
            {
                return false;
            }
        }

        return true;
    }

    private static async Task<bool> ActiveAsync(IUnitOfWork work, DictionaryKind kind, int? id, int? currentId, CancellationToken ct) =>
        id is not int value || value == currentId || await work.Dictionaries.FindAsync(kind, value, ct) is { IsActive: true };

    private static async Task<bool> LocationAvailableAsync(IUnitOfWork work, int locationId, int editionId, CancellationToken ct)
    {
        if (await work.Locations.FindTemporaryAsync(editionId, locationId, ct) is { } temporary)
        {
            return temporary.IsActive;
        }

        return await work.Locations.FindPermanentAsync(locationId, ct) is { IsActive: true, BuildingId: int buildingId }
            && await work.Buildings.FindAsync(buildingId, ct) is { IsActive: true };
    }
}