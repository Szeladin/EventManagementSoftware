using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Tests.Privacy;

public sealed class ClauseUseCaseTests
{
    private static readonly DateOnly Day = new(2030, 5, 1);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 6, 1, 10, 0, 0, TimeSpan.Zero));
    private readonly Clauses clauses = new();
    private readonly FakeDatabase database = new();

    private sealed class Clauses : IPrivacyClauses
    {
        public List<PrivacyClauseVersion> Versions { get; } = [];

        public Task<IReadOnlyList<PrivacyClauseVersion>> ListVersionsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PrivacyClauseVersion>>(Versions);
    }

    private static PrivacyClauseVersion Version(int no, DateOnly validFrom) =>
        PrivacyClauseVersion.Create(no, $"Klauzula {no}", null, validFrom, Day, null, DateTimeOffset.MinValue);

    private Task<Result> AddAsync(ClauseInput input) =>
        new AddClauseVersion(database, Access.Guard(Access.Admin), time).ExecuteAsync(input);

    [Fact]
    public async Task VersionsComeNewestFirstWithTheirState()
    {
        clauses.Versions.AddRange([Version(1, Day), Version(3, Day.AddMonths(3)), Version(2, Day.AddDays(10))]);

        var versions = await new ListClauseVersions(clauses, Access.Guard(Access.Admin), time).ExecuteAsync();

        Assert.Equal(
            [(3, ClauseState.Planned), (2, ClauseState.Current), (1, ClauseState.Past)], versions.Select(v => (v.VersionNo, v.State)));
        Assert.Equal(("Klauzula 2", Day.AddDays(10), false), (versions[1].ContentPl, versions[1].ValidFrom, versions[1].HasPlaceholders));
    }

    [Fact]
    public async Task OnlyAdministratorWithTwoFactorSeesAndAddsVersions()
    {
        foreach (var actor in new[] { Access.AdminWithoutTwoFactor, Access.Keeper, Access.User })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => new ListClauseVersions(clauses, Access.Guard(actor), time).ExecuteAsync());
            await Assert.ThrowsAsync<AccessDeniedException>(() =>
                new AddClauseVersion(database, Access.Guard(actor), time).ExecuteAsync(new ClauseInput("Treść", null, new DateOnly(2030, 6, 1), 1)));
        }

        Assert.Empty(database.Clauses.Added);
    }

    [Fact]
    public async Task NewVersionGetsTheNextNumberAndItsAuthor()
    {
        database.Clauses.Last = 4;

        Assert.True((await AddAsync(new ClauseInput(" Treść ", " ", new DateOnly(2030, 6, 1), 4))).Succeeded);

        var added = Assert.Single(database.Clauses.Added);
        Assert.Equal(
            (5, "Treść", null, new DateOnly(2030, 6, 1), Access.Admin.UserId, time.GetUtcNow()),
            (added.VersionNo, added.ContentPl, added.ContentEn, added.ValidFrom, added.CreatedById, added.CreatedAt));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task VersionAddedMeanwhileIsNotCovered()
    {
        database.Clauses.Last = 4;
        Assert.Equal(AppErrors.Concurrency, (await AddAsync(new ClauseInput("Treść", null, new DateOnly(2030, 6, 1), 3))).Error);

        database.NextSave = Result.Fail(AppErrors.DuplicateName);
        Assert.Equal(AppErrors.Concurrency, (await AddAsync(new ClauseInput("Treść", null, new DateOnly(2030, 6, 1), 4))).Error);
    }

    [Fact]
    public async Task PastDateAndEmptyContentAreRejected()
    {
        Assert.Equal(DomainErrors.ClauseDateInPast, (await AddAsync(new ClauseInput("Treść", null, new DateOnly(2030, 5, 31), 1))).Error);
        Assert.Equal(DomainErrors.NameRequired, (await AddAsync(new ClauseInput(" ", "Content", new DateOnly(2030, 6, 1), 1))).Error);
        Assert.Empty(database.Clauses.Added);
    }

    [Fact]
    public async Task CurrentClauseIsLatestInForce()
    {
        clauses.Versions.AddRange([Version(1, Day), Version(2, Day.AddDays(10)), Version(3, Day.AddMonths(3))]);

        var clause = await new GetCurrentClause(clauses, time).ExecuteAsync();

        Assert.Equal(2, clause!.VersionNo);
    }
}
