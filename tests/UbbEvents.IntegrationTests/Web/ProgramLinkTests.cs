using System.Data.Common;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Editions;
using UbbEvents.Web.Components.Layout;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ProgramLinkTests
{
    private static PublicEdition Edition(int id) => new(
        id, "Edycja", null, null, null, new DateOnly(2030, 5, 20), new DateOnly(2030, 5, 21), TimeWindowState.Open, null, null, null, [], null);

    private static async Task<string> HrefAsync(IReadOnlyList<PublicEdition>? current)
    {
        using var cache = new ProgramLiveCache(new Places());
        return await new ProgramLink(new ListPublicEditions(new Queries(current), TimeProvider.System), cache, TimeProvider.System).HrefAsync();
    }

    [Fact]
    public async Task OnlyCurrentEditionLeadsToItsProgram()
    {
        Assert.Equal("wydarzenie/7", await HrefAsync([Edition(7)]));
        Assert.Equal("", await HrefAsync([Edition(7), Edition(8)]));
        Assert.Equal("", await HrefAsync([]));
    }

    [Fact]
    public async Task DatabaseFailureLeadsToTheHomePage() => Assert.Equal("", await HrefAsync(null));

    private sealed class Offline : DbException;

    private sealed class Queries(IReadOnlyList<PublicEdition>? current) : IProgramQueries
    {
        public Task<ProgramSource?> GetAsync(int editionId, DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<ProgramSource?>(null);

        public Task<ProgramActivity?> ActivityAsync(int offerId, DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<ProgramActivity?>(null);

        public Task<ProgramPathPage?> PathAsync(int pathId, DateOnly today, CancellationToken ct = default) =>
            Task.FromResult<ProgramPathPage?>(null);

        public Task<IReadOnlyList<PublicEdition>> CurrentEditionsAsync(DateOnly today, CancellationToken ct = default) =>
            current is null ? throw new Offline() : Task.FromResult(current);
    }

    private sealed class Places : IPlacesChanges
    {
        public long Version => 1;

        public Task<long> WaitAsync(long seen, CancellationToken ct = default) => Task.FromResult(seen);
    }
}
