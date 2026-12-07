using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Tests.Editions;

public sealed class EditionUseCaseTests
{
    private static readonly DateOnly Start = new(2030, 5, 20);
    private static readonly DateOnly End = new(2030, 5, 22);

    private readonly FakeDatabase database = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 1, 8, 0, 0, TimeSpan.Zero));

    private static EditionInput Input(int? id = null, string name = "Festiwal Nauki", string? version = null) =>
        new(id, name, null, null, null, Start, End, version);

    private Edition StoreEdition(int id = 1) =>
        database.Editions.Store(id, Edition.Create("Festiwal Nauki", null, null, null, Start, End));

    private Task<Result<int>> SaveAsync(EditionInput input) =>
        new SaveEdition(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task NewEditionIsAddedAsDraft()
    {
        var result = await SaveAsync(Input(name: "  Festiwal 2030 "));

        Assert.True(result.Succeeded);
        var edition = Assert.Single(database.Editions.Added);
        Assert.Equal(("Festiwal 2030", false), (edition.NamePl, edition.IsPublished));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task EditionChangesWithCurrentVersion()
    {
        var edition = StoreEdition();

        var result = await SaveAsync(Input(1, "Festiwal zmieniony", FakeEditionRepository.CurrentVersion));

        Assert.True(result.Succeeded);
        Assert.Equal("Festiwal zmieniony", edition.NamePl);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task StaleVersionIsRejectedWithoutSaving()
    {
        var edition = StoreEdition();

        var result = await SaveAsync(Input(1, "Festiwal zmieniony", "stara"));

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Equal("Festiwal Nauki", edition.NamePl);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EndBeforeStartReturnsItsCodeAndSavesNothing()
    {
        var result = await SaveAsync(Input() with { StartDate = End, EndDate = Start });

        Assert.Equal(DomainErrors.DateRange, result.Error);
        Assert.Empty(database.Editions.Added);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task PublishingCanBeUndone()
    {
        var edition = StoreEdition();
        var publish = new SetEditionPublished(database, Access.Guard(Access.Admin), time);

        Assert.True((await publish.ExecuteAsync(1, true)).Succeeded);
        Assert.True(edition.IsPublished);
        Assert.Equal(("Festiwal Nauki", Start, End), (edition.MainEvents.Single().NamePl, edition.SingleEvent!.StartDate, edition.SingleEvent.EndDate));

        Assert.True((await publish.ExecuteAsync(1, false)).Succeeded);
        Assert.False(edition.IsPublished);
        Assert.Equal(2, database.Saves);
    }

    [Fact]
    public async Task EditionWithUpcomingReservationsCannotBeHidden()
    {
        var edition = StoreEdition();
        edition.Publish();
        database.Editions.Upcoming[1] = 3;

        var result = await new SetEditionPublished(database, Access.Guard(Access.Admin), time).ExecuteAsync(1, false);

        Assert.Equal(DomainErrors.EditionHasReservations, result.Error);
        Assert.True(edition.IsPublished);
        Assert.Equal(time.Today(), database.Editions.AskedFor);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task DraftIsRemoved()
    {
        var edition = StoreEdition();

        var result = await new DeleteEdition(database, Access.Guard(Access.Admin)).ExecuteAsync(1);

        Assert.True(result.Succeeded);
        Assert.Same(edition, Assert.Single(database.Editions.Removed));
        Assert.Equal(1, database.Saves);
    }

    [Theory]
    [InlineData(1, 0, 1, 0, AppErrors.EditionHasActiveOffers)]
    [InlineData(0, 0, 0, 1, AppErrors.EditionHadReservations)]
    [InlineData(0, 2, 0, 3, AppErrors.EditionHadReservations)]
    public async Task ActiveOffersAndReservationsBlockRemovalAlsoWithConfirmedName(
        int drafts, int closed, int active, int reservations, string expected)
    {
        var edition = StoreEdition();
        database.Editions.Contents[1] = new EditionContents(drafts, closed, active, reservations);

        var result = await new DeleteEdition(database, Access.Guard(Access.Admin)).ExecuteAsync(1, edition.NamePl);

        Assert.Equal(expected, result.Error);
        Assert.Empty(database.Editions.Removed);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public async Task DraftsAndClosedOffersNeedTheExactName(int drafts, int closed)
    {
        var edition = StoreEdition();
        database.Editions.Contents[1] = new EditionContents(drafts, closed, 0, 0);
        var delete = new DeleteEdition(database, Access.Guard(Access.Admin));

        Assert.Equal(AppErrors.EditionNameMismatch, (await delete.ExecuteAsync(1)).Error);
        Assert.Equal(AppErrors.EditionNameMismatch, (await delete.ExecuteAsync(1, edition.NamePl.ToUpperInvariant())).Error);
        Assert.Empty(database.Editions.Removed);

        Assert.True((await delete.ExecuteAsync(1, $" {edition.NamePl} ")).Succeeded);
        Assert.Single(database.Editions.Removed);
    }

    [Fact]
    public async Task ContentsNeedEditionPermission() =>
        await Assert.ThrowsAsync<AccessDeniedException>(
            () => new GetEditionContents(database, Access.Guard(Access.Keeper)).ExecuteAsync(1));

    [Fact]
    public async Task PublishedEditionIsNotRemoved()
    {
        StoreEdition().Publish();

        var result = await new DeleteEdition(database, Access.Guard(Access.Admin)).ExecuteAsync(1);

        Assert.Equal(DomainErrors.EditionPublished, result.Error);
        Assert.Empty(database.Editions.Removed);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task UnknownEditionIsNotFound()
    {
        var guard = Access.Guard(Access.Admin);

        Assert.Equal(AppErrors.NotFound, (await SaveAsync(Input(7, version: FakeEditionRepository.CurrentVersion))).Error);
        Assert.Equal(AppErrors.NotFound, (await new SetEditionPublished(database, guard, time).ExecuteAsync(7, true)).Error);
        Assert.Equal(AppErrors.NotFound, (await new DeleteEdition(database, guard).ExecuteAsync(7)).Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task AccountWithoutEditionPermissionIsDenied()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new SaveEdition(database, Access.Guard(Access.Keeper)).ExecuteAsync(Input()));
        Assert.Empty(database.Editions.Added);
    }
}