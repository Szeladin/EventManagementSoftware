using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.IntegrationTests.Database;

[Collection(DatabaseCollection.Name)]
public sealed class SaveTests(DatabaseFixture fixture)
{
    private IDbContextFactory<AppDbContext> Factory => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    private IUnitOfWorkFactory Units => fixture.Services.GetRequiredService<IUnitOfWorkFactory>();

    [LocalDbFact]
    public async Task DuplicateNameBecomesDuplicateNameError()
    {
        await using var db = await Factory.CreateDbContextAsync();
        db.Add(DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 999));

        var result = await db.TrySaveAsync(default);

        Assert.Equal(AppErrors.DuplicateName, result.Error);
    }

    [LocalDbFact]
    public async Task RemovingBuildingWithRoomsBecomesInUseError()
    {
        await using var db = await Factory.CreateDbContextAsync();
        var building = await db.Buildings.FirstAsync(b => b.Name == "Budynek L");
        db.Remove(building);

        var result = await db.TrySaveAsync(default);

        Assert.Equal(AppErrors.InUse, result.Error);
    }

    [LocalDbFact]
    public async Task BrokenCheckConstraintIsNotTakenForRecordInUse()
    {
        await using var db = await Factory.CreateDbContextAsync();

        var ex = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE AppSettings SET Id = 2"));

        Assert.Equal(547, ex.Number);
        Assert.Equal(DbFailure.None, SqlErrors.Classify(ex));
    }

    [LocalDbFact]
    public async Task ApplyAsyncStopsOnBrokenRuleAndSavesNothing()
    {
        int buildingId;
        await using (var db = await Factory.CreateDbContextAsync())
        {
            buildingId = (await db.Buildings.FirstAsync(b => b.Name == "Budynek H")).Id;
        }

        await using (var work = await Units.BeginAsync())
        {
            var building = await work.Buildings.FindAsync(buildingId);

            var result = await work.ApplyAsync(() => building!.Update(" ", null));

            Assert.Equal(DomainErrors.NameRequired, result.Error);
        }

        await using var check = await Factory.CreateDbContextAsync();
        Assert.True(await check.Buildings.AnyAsync(b => b.Name == "Budynek H"));
    }

    [LocalDbFact]
    public async Task ChangeMadeMeanwhileBecomesConcurrencyError()
    {
        int editionId;
        string formVersion;
        await using (var db = await Factory.CreateDbContextAsync())
        {
            var created = await TestData.EditionAsync(db);
            editionId = created.Edition.Id;
            formVersion = db.RowVersionOf(created.Edition);
        }

        await using (var other = await Factory.CreateDbContextAsync())
        {
            (await other.Editions.SingleAsync(e => e.Id == editionId)).UpdateReservationSettings(2, 1);
            await other.SaveChangesAsync();
        }

        await using var mine = await Factory.CreateDbContextAsync();
        var edition = await mine.Editions.SingleAsync(e => e.Id == editionId);
        Assert.True(mine.TrySetRowVersion(edition, formVersion));
        edition.UpdateReservationSettings(5, 1);

        var result = await mine.TrySaveAsync(default);

        Assert.Equal(AppErrors.Concurrency, result.Error);
    }

    [LocalDbFact]
    public async Task InvalidRowVersionFromFormIsRejected()
    {
        await using var db = await Factory.CreateDbContextAsync();
        var edition = (await TestData.EditionAsync(db)).Edition;

        Assert.False(db.TrySetRowVersion(edition, "to-nie-jest-wersja"));
        Assert.False(db.TrySetRowVersion(edition, null));
    }
}