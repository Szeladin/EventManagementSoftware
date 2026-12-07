using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Domain.Offers;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Seeding;

namespace UbbEvents.IntegrationTests.Database;

[Collection(DatabaseCollection.Name)]
public sealed class DatabaseTests(DatabaseFixture fixture)
{
    private IServiceProvider Services => fixture.Services;

    private IDbContextFactory<AppDbContext> Factory => Services.GetRequiredService<IDbContextFactory<AppDbContext>>();

    [LocalDbFact]
    public async Task MigrationsMatchTheModel()
    {
        await using var db = await Factory.CreateDbContextAsync();

        Assert.False(db.Database.HasPendingModelChanges());
        Assert.True(await db.Users.AnyAsync(u => u.Email == DatabaseFixture.AdminEmail));
        Assert.Contains("Admin", await db.Roles.Select(r => r.Name).ToListAsync());
    }

    [LocalDbFact]
    public async Task SeedingAgainAddsNothing()
    {
        var before = await CountStartupDataAsync();

        await StartupData.SeedAsync(Services);

        Assert.Equal(before, await CountStartupDataAsync());
    }

    [LocalDbFact]
    public async Task StandKeepsDisabledFormSections()
    {
        await using var db = await Factory.CreateDbContextAsync();

        var stand = await db.ActivityTypes.AsNoTracking().SingleAsync(t => t.NamePl == "Stoisko");

        Assert.False(stand.HasSchedule);
        Assert.False(stand.HasParticipantLimit);
    }

    [LocalDbFact]
    public async Task OfferIsSavedWithItsLeadersEquipmentAndHistory()
    {
        int offerId;
        await using (var db = await Factory.CreateDbContextAsync())
        {
            var (_, mainEvent) = await TestData.EditionAsync(db);
            offerId = (await TestData.AcceptedOfferAsync(db, mainEvent)).Id;
        }

        await using var read = await Factory.CreateDbContextAsync();
        var offer = await read.Offers
            .Include(o => o.Leaders)
            .Include(o => o.Equipment)
            .Include(o => o.History)
            .SingleAsync(o => o.Id == offerId);

        Assert.Equal(OfferStatus.Accepted, offer.Status);
        Assert.Equal("anna.nowak@example.com", Assert.Single(offer.Leaders).Email);
        Assert.Equal(2, Assert.Single(offer.Equipment).Quantity);
        Assert.Equal(
            [OfferHistoryAction.Created, OfferHistoryAction.Submitted, OfferHistoryAction.Accepted],
            offer.History.OrderBy(h => h.Id).Select(h => h.Action));
    }

    [LocalDbFact]
    public async Task DatabaseRejectsMoreReservedPlacesThanTheLimit()
    {
        await using var db = await Factory.CreateDbContextAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);

        var ex = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync($"UPDATE Slots SET ReservedPlaces = 21 WHERE Id = {slot.Id}"));

        Assert.Equal(547, ex.Number);
    }

    [LocalDbFact]
    public async Task ConcurrentChangeOfEditionIsDetected()
    {
        int editionId;
        await using (var db = await Factory.CreateDbContextAsync())
        {
            editionId = (await TestData.EditionAsync(db)).Edition.Id;
        }

        await using var first = await Factory.CreateDbContextAsync();
        await using var second = await Factory.CreateDbContextAsync();
        var mine = await first.Editions.SingleAsync(e => e.Id == editionId);
        var theirs = await second.Editions.SingleAsync(e => e.Id == editionId);

        mine.UpdateReservationSettings(2, 1);
        await first.SaveChangesAsync();
        theirs.UpdateReservationSettings(3, 1);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [LocalDbFact]
    public async Task OfferHasAtMostOnePendingChangeRequest()
    {
        await using var db = await Factory.CreateDbContextAsync();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var change = new OfferChange(
            "Drukowanie 3D dla zaawansowanych", 90, 2, 20, null, null,
            [new OfferLeaderData(null, "Anna", "Nowak", "anna.nowak@example.com")], []);

        db.OfferChangeRequests.Add(OfferChangeRequest.Create(offer.Id, offer.AuthorId!, change, TestData.Now));
        await db.SaveChangesAsync();
        db.OfferChangeRequests.Add(OfferChangeRequest.Create(offer.Id, offer.AuthorId!, change, TestData.Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    private async Task<(int Roles, int Permissions, int Users, int Dictionaries, int Rooms, int Clauses, int Settings)> CountStartupDataAsync()
    {
        await using var db = await Factory.CreateDbContextAsync();
        var dictionaries = await db.ActivityTypes.CountAsync() + await db.TargetGroups.CountAsync()
            + await db.ScienceFields.CountAsync() + await db.EquipmentTypes.CountAsync();
        return (
            await db.Roles.CountAsync(),
            await db.RolePermissions.CountAsync(),
            await db.Users.CountAsync(),
            dictionaries,
            await db.Locations.CountAsync(),
            await db.PrivacyClauseVersions.CountAsync(),
            await db.AppSettings.CountAsync());
    }
}