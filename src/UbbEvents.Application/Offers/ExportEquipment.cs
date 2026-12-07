using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public sealed record EquipmentTotalRow(
    string MainEventNamePl, string? MainEventNameEn, string EquipmentNamePl, string? EquipmentNameEn, int Quantity, int Offers);

public sealed record EquipmentOfferRow(
    int OfferId,
    string Title,
    OfferStatus Status,
    string MainEventNamePl,
    string? MainEventNameEn,
    string? UnitNamePl,
    string? UnitNameEn,
    string? EquipmentNamePl,
    string? EquipmentNameEn,
    int? Quantity,
    string? MaterialsNote);

public sealed record EquipmentExport(IReadOnlyList<EquipmentTotalRow> Totals, IReadOnlyList<EquipmentOfferRow> Items);

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class ExportEquipment(
    IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<EquipmentExport> ExecuteAsync(OfferReviewFilter filter, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ExportEquipment>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        var basic = new OfferReviewFilter(
            EditionId: filter.EditionId, UnitId: filter.UnitId, ActivityTypeId: filter.ActivityTypeId, AllEditions: filter.AllEditions,
            MainEventId: filter.MainEventId);
        var export = await queries.EquipmentAsync(access, actor.UserId, basic, time.Today(), ct);

        await using var work = await units.BeginAsync(ct);
        work.AuditLog.Add(AuditEntry.Create(
            time.GetUtcNow(), actor.UserId, AuditAction.Export, AuditEntities.OfferEquipment, null,
            AuditChanges.Details(("Kind", "Equipment"), ("Rows", export.Items.Count))));
        await work.SaveRequiredAsync(ct);
        return export;
    }
}