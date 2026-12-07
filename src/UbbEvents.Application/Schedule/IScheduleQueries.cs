using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Schedule;

public interface IScheduleQueries
{
    Task<IReadOnlyList<ScheduleEventOption>> MainEventsAsync(MainEventAccess access, CancellationToken ct = default);

    Task<ScheduleOfferPage> ListAsync(
        MainEventAccess access, ScheduleListFilter filter, int skip, int take, CancellationToken ct = default);

    Task<SchedulePlan?> GetAsync(int offerId, CancellationToken ct = default);

    Task<IReadOnlyList<GridRow>> GridAsync(DateOnly day, CancellationToken ct = default);
}