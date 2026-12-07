using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Reservations;

public enum ReservationExportScope
{
    MainEvent = 0,
    Term = 1,
    Path = 2,
}

public sealed record TermReservations(PanelTermRow Term, IReadOnlyList<PanelReservationRow> Reservations);

public sealed record PathReservations(PanelPathRow Path, IReadOnlyList<PanelReservationRow> Reservations);

public sealed record ReservationExport(
    string NamePl, string? NameEn, IReadOnlyList<TermReservations> Terms, IReadOnlyList<PathReservations> Paths)
{
    public int Rows => Terms.Sum(t => t.Reservations.Count) + Paths.Sum(p => p.Reservations.Count);
}

public interface IReservationExportQueries
{
    Task<ReservationExport?> EventAsync(int mainEventId, CancellationToken ct = default);
}

[RequiresPermission(Permissions.ManageReservations)]
public sealed class ExportReservations(
    IReservationExportQueries exports, IReservationQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles,
    AccessGuard guard, TimeProvider time)
{
    public async Task<ReservationExport?> ExecuteAsync(ReservationExportScope scope, int id, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ExportReservations>(ct))!;
        await using var work = await units.BeginAsync(ct);
        var access = await PanelAccess.LoadAsync(work, roles, actor, ct);
        if (await LoadAsync(scope, id, ct) is not { } found || !access.Covers(found.MainEventId))
        {
            return null;
        }

        work.AuditLog.Add(AuditEntry.Create(
            time.GetUtcNow(), actor.UserId, AuditAction.Export, AuditEntities.Reservation, null,
            AuditChanges.Details(("Kind", "Reservations"), ("Scope", scope), ("Id", id), ("Rows", found.Export.Rows), ("PersonalData", true))));
        await work.SaveRequiredAsync(ct);
        return found.Export;
    }

    private async Task<(int MainEventId, ReservationExport Export)?> LoadAsync(ReservationExportScope scope, int id, CancellationToken ct)
    {
        if (scope == ReservationExportScope.Term)
        {
            return await queries.TermAsync(id, ct) is { } term
                ? (term.MainEventId, new ReservationExport(term.Term.Title, null, [new(term.Term, term.Reservations)], []))
                : null;
        }

        if (scope == ReservationExportScope.Path)
        {
            return await queries.PathAsync(id, ct) is { } path
                ? (path.MainEventId, new ReservationExport(path.Path.NamePl, path.Path.NameEn, [], [new(path.Path, path.Reservations)]))
                : null;
        }

        return await exports.EventAsync(id, ct) is { } all ? (id, all) : null;
    }
}