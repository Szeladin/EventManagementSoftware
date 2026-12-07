using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Application.Offers;

public sealed record OfferExportRow(
    int Id,
    string Title,
    OfferStatus Status,
    OfferRecommendation Recommendation,
    string EditionNamePl,
    string? EditionNameEn,
    string MainEventNamePl,
    string? MainEventNameEn,
    string? UnitNamePl,
    string? UnitNameEn,
    string? ActivityTypeNamePl,
    string? ActivityTypeNameEn,
    string? ScienceFieldNamePl,
    string? ScienceFieldNameEn,
    string? TargetGroupNamePl,
    string? TargetGroupNameEn,
    int? DurationMinutes,
    int? Repetitions,
    int? MaxParticipants,
    string? AuthorName,
    string? AuthorEmail,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset UpdatedAt);

public sealed record OfferLeaderExportRow(int OfferId, string Title, string FirstName, string LastName, string Email);

public sealed record OfferExport(IReadOnlyList<OfferExportRow> Offers, IReadOnlyList<OfferLeaderExportRow> Leaders);

[RequiresAnyPermission(Permissions.RecommendOffers, Permissions.DecideOffers)]
public sealed class ExportOffers(
    IOfferReviewQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<OfferExport> ExecuteAsync(OfferReviewFilter filter, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ExportOffers>(ct))!;
        var access = await ReviewAccess.LoadAsync(units, roles, actor, ct);
        var export = await queries.ExportAsync(access, actor.UserId, filter, time.Today(), ct);

        await using var work = await units.BeginAsync(ct);
        work.AuditLog.Add(AuditEntry.Create(
            time.GetUtcNow(), actor.UserId, AuditAction.Export, AuditEntities.Offer, null,
            AuditChanges.Details(("Kind", "Offers"), ("Rows", export.Offers.Count), ("Leaders", export.Leaders.Count))));
        await work.SaveRequiredAsync(ct);
        return export;
    }
}