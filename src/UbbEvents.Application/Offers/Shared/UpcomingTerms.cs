using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Offers;

internal static class UpcomingTerms
{
    public static async Task<IReadOnlyList<Slot>> FindAsync(IUnitOfWork work, int offerId, DateTime localNow, CancellationToken ct) =>
        [.. (await work.Slots.ForOfferAsync(offerId, ct))
            .Where(s => !s.IsCancelled && !ReservationRules.HasStarted(s.Date, s.StartTime, localNow))];

    public static async Task<IReadOnlyList<string>> PublishedPathsAsync(IUnitOfWork work, IReadOnlyList<Slot> slots, CancellationToken ct)
    {
        var names = new SortedSet<string>(StringComparer.CurrentCulture);
        foreach (var slot in slots)
        {
            names.UnionWith((await work.Slots.ActivePathsAsync(slot.Id, ct)).Where(p => p.Path.IsPublished).Select(p => p.Path.NamePl));
        }

        return [.. names];
    }
}
