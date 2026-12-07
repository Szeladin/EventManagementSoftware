using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Schedule;

public sealed record ScheduleExportRow(
    int SlotId,
    string MainEventNamePl,
    string? MainEventNameEn,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? BuildingName,
    string LocationName,
    int OfferId,
    string Title,
    string? UnitNamePl,
    string? UnitNameEn,
    int? Capacity,
    int ReservedPlaces,
    ReservationKinds AllowedKinds,
    SlotStatus Status,
    IReadOnlyList<NamedOption> Paths)
{
    public int? FreePlaces => Capacity is null ? null : Slot.FreePlacesOf(Capacity, ReservedPlaces);
}

public interface IScheduleExportQueries
{
    Task<IReadOnlyList<ScheduleExportRow>> ExportAsync(MainEventAccess access, int? mainEventId, CancellationToken ct = default);
}

[RequiresPermission(Permissions.PlanSchedule)]
public sealed class ExportSchedule(
    IScheduleExportQueries queries, IUnitOfWorkFactory units, IRoleAccessProvider roles, AccessGuard guard, TimeProvider time)
{
    public async Task<IReadOnlyList<ScheduleExportRow>> ExecuteAsync(int? mainEventId, CancellationToken ct = default)
    {
        var actor = (await guard.EnsureAsync<ExportSchedule>(ct))!;
        var access = await PlanAccess.LoadAsync(units, roles, actor, ct);
        var rows = await queries.ExportAsync(access, mainEventId, ct);

        await using var work = await units.BeginAsync(ct);
        work.AuditLog.Add(AuditEntry.Create(
            time.GetUtcNow(), actor.UserId, AuditAction.Export, AuditEntities.Slot, null,
            AuditChanges.Details(("Kind", "Schedule"), ("MainEventId", mainEventId), ("Rows", rows.Count))));
        await work.SaveRequiredAsync(ct);
        return rows;
    }
}