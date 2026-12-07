using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Configuration;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Editions;

[Collection(DatabaseCollection.Name)]
public sealed class EditionSettingsTests(DatabaseFixture fixture)
{
    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<int> NewEditionAsync()
    {
        await using var db = await DbAsync();
        return (await TestData.EditionAsync(db)).Edition.Id;
    }

    private Task<Result<int>> SaveLocationAsync(TemporaryLocationInput input) =>
        RunAsync(s => s.GetRequiredService<SaveTemporaryLocation>().ExecuteAsync(input));

    [LocalDbFact]
    public async Task ReservationSettingsAreSavedWithVersionCheck()
    {
        var id = await NewEditionAsync();
        var opened = (await RunAsync(s => s.GetRequiredService<GetEdition>().ExecuteAsync(id)))!.RowVersion;
        var update = (ReservationSettingsInput input) => RunAsync(s => s.GetRequiredService<UpdateReservationSettings>().ExecuteAsync(input));

        Assert.True((await update(new ReservationSettingsInput(id, 3, 2, opened))).Succeeded);
        Assert.Equal(AppErrors.Concurrency, (await update(new ReservationSettingsInput(id, 5, 5, opened))).Error);

        var details = (await RunAsync(s => s.GetRequiredService<GetEdition>().ExecuteAsync(id)))!;
        Assert.Equal((3, 2), (details.ChangeDeadlineDays, details.ReminderDaysBefore));
    }

    [LocalDbFact]
    public async Task TemporaryLocationsAreListedAndUniquePerEdition()
    {
        var first = await NewEditionAsync();
        var second = await NewEditionAsync();

        Assert.True((await SaveLocationAsync(new TemporaryLocationInput(first, null, "Namiot", 40))).Succeeded);
        Assert.True((await SaveLocationAsync(new TemporaryLocationInput(second, null, "Namiot", null))).Succeeded);
        Assert.Equal(AppErrors.DuplicateName, (await SaveLocationAsync(new TemporaryLocationInput(first, null, "Namiot", null))).Error);

        var listed = Assert.Single(await RunAsync(s => s.GetRequiredService<ListTemporaryLocations>().ExecuteAsync(first)));
        Assert.Equal(("Namiot", 40, true), (listed.Name, listed.Capacity, listed.IsActive));
    }

    [LocalDbFact]
    public async Task RoomUseCasesDoNotReachTemporaryLocations()
    {
        var edition = await NewEditionAsync();
        var id = (await SaveLocationAsync(new TemporaryLocationInput(edition, null, "Plac", null))).Value;

        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<SetLocationActive>().ExecuteAsync(id, false))).Error);
        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<DeleteLocation>().ExecuteAsync(id))).Error);
        Assert.True((await RunAsync(s => s.GetRequiredService<SetTemporaryLocationActive>().ExecuteAsync(edition, id, false))).Succeeded);
        Assert.False(Assert.Single(await RunAsync(s => s.GetRequiredService<ListTemporaryLocations>().ExecuteAsync(edition))).IsActive);
    }

    [LocalDbFact]
    public async Task TemporaryLocationWithSlotIsKept()
    {
        int editionId, locationId;
        await using (var db = await DbAsync())
        {
            var (edition, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var location = Location.CreateTemporary(edition.Id, "Namiot", 30);
            db.Locations.Add(location);
            await db.SaveChangesAsync();
            db.Slots.Add(Slot.Plan(offer, mainEvent, new SlotTerm(TestData.FirstDay, new TimeOnly(10, 0), null, location.Id, 20)));
            await db.SaveChangesAsync();
            (editionId, locationId) = (edition.Id, location.Id);
        }

        var result = await RunAsync(s => s.GetRequiredService<DeleteTemporaryLocation>().ExecuteAsync(editionId, locationId));

        Assert.Equal(AppErrors.InUse, result.Error);
    }

    [LocalDbFact]
    public async Task GlobalSettingsAreSavedAndReadBack()
    {
        var original = await RunAsync(s => s.GetRequiredService<GetAppSettings>().ExecuteAsync());
        try
        {
            var changed = new AppSettingsItem(14, 12, 36, 60, original.RowVersion);
            Assert.True((await RunAsync(s => s.GetRequiredService<UpdateAppSettings>().ExecuteAsync(changed))).Succeeded);

            var read = await RunAsync(s => s.GetRequiredService<GetAppSettings>().ExecuteAsync());
            Assert.Equal(changed with { RowVersion = read.RowVersion }, read);
            Assert.NotEqual(original.RowVersion, read.RowVersion);
            var stale = await RunAsync(s => s.GetRequiredService<UpdateAppSettings>().ExecuteAsync(original));
            Assert.Equal(AppErrors.Concurrency, stale.Error);
        }
        finally
        {
            var current = await RunAsync(s => s.GetRequiredService<GetAppSettings>().ExecuteAsync());
            await RunAsync(s => s.GetRequiredService<UpdateAppSettings>().ExecuteAsync(original with { RowVersion = current.RowVersion }));
        }
    }
}