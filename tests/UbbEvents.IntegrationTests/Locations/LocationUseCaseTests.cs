using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Locations;
using UbbEvents.Domain.Common;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Locations;

[Collection(DatabaseCollection.Name)]
public sealed class LocationUseCaseTests(DatabaseFixture fixture)
{
    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString("N")[..6]}";

    private async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        return await action(scope.ServiceProvider);
    }

    private Task<Result<int>> SaveBuildingAsync(BuildingInput input) =>
        RunAsync(s => s.GetRequiredService<SaveBuilding>().ExecuteAsync(input));

    private Task<Result<int>> SaveRoomAsync(RoomInput input) =>
        RunAsync(s => s.GetRequiredService<SaveRoom>().ExecuteAsync(input));

    private Task<IReadOnlyList<RoomItem>> RoomsAsync(int buildingId) =>
        RunAsync(s => s.GetRequiredService<ListRooms>().ExecuteAsync(buildingId));

    private async Task<BuildingItem> BuildingAsync(int id) =>
        Assert.Single(await RunAsync(s => s.GetRequiredService<ListBuildings>().ExecuteAsync()), b => b.Id == id);

    private async Task<int> NewBuildingAsync() => (await SaveBuildingAsync(new BuildingInput(null, Unique("Budynek"), null))).Value;

    [LocalDbFact]
    public async Task BuildingIsSavedAndListedWithRoomCount()
    {
        var name = Unique("Budynek C");

        var id = (await SaveBuildingAsync(new BuildingInput(null, $"  {name} ", "ul. Willowa 2"))).Value;
        await SaveRoomAsync(new RoomInput(id, null, "C101", 30));
        await SaveRoomAsync(new RoomInput(id, null, "C102", null));

        var building = await BuildingAsync(id);
        Assert.Equal((name, "ul. Willowa 2", true, 2), (building.Name, building.Address, building.IsActive, building.RoomCount));
    }

    [LocalDbFact]
    public async Task BuildingNameTakenIsRejected()
    {
        var result = await SaveBuildingAsync(new BuildingInput(null, "Budynek L", null));

        Assert.Equal(AppErrors.DuplicateName, result.Error);
    }

    [LocalDbFact]
    public async Task RoomNameIsUniqueOnlyWithinItsBuilding()
    {
        var first = await NewBuildingAsync();
        var second = await NewBuildingAsync();
        await SaveRoomAsync(new RoomInput(first, null, "S1", null));

        Assert.Equal(AppErrors.DuplicateName, (await SaveRoomAsync(new RoomInput(first, null, " S1 ", 10))).Error);
        Assert.True((await SaveRoomAsync(new RoomInput(second, null, "S1", 10))).Succeeded);
    }

    [LocalDbFact]
    public async Task RoomIsUpdatedAndListedByName()
    {
        var buildingId = await NewBuildingAsync();
        var id = (await SaveRoomAsync(new RoomInput(buildingId, null, "B2", null))).Value;
        await SaveRoomAsync(new RoomInput(buildingId, null, "A1", null));

        var result = await SaveRoomAsync(new RoomInput(buildingId, id, "B2", 120));

        Assert.True(result.Succeeded);
        var rooms = await RoomsAsync(buildingId);
        Assert.Equal(["A1", "B2"], rooms.Select(r => r.Name));
        Assert.Equal(120, rooms[1].Capacity);
    }

    [LocalDbFact]
    public async Task CapacityOutOfRangeComesBackAsItsCode()
    {
        var result = await SaveRoomAsync(new RoomInput(await NewBuildingAsync(), null, "Hala", 0));

        Assert.Equal(DomainErrors.ValueOutOfRange, result.Error);
    }

    [LocalDbFact]
    public async Task RoomFromAnotherBuildingIsNotFound()
    {
        var first = await NewBuildingAsync();
        var roomId = (await SaveRoomAsync(new RoomInput(first, null, "X1", null))).Value;

        var result = await SaveRoomAsync(new RoomInput(await NewBuildingAsync(), roomId, "X1", 10));

        Assert.Equal(AppErrors.NotFound, result.Error);
    }

    [LocalDbFact]
    public async Task HiddenBuildingKeepsItsRoomsAsTheyWere()
    {
        var buildingId = await NewBuildingAsync();
        var hidden = (await SaveRoomAsync(new RoomInput(buildingId, null, "R1", null))).Value;
        await SaveRoomAsync(new RoomInput(buildingId, null, "R2", null));
        await RunAsync(s => s.GetRequiredService<SetLocationActive>().ExecuteAsync(hidden, active: false));

        await RunAsync(s => s.GetRequiredService<SetBuildingActive>().ExecuteAsync(buildingId, active: false));
        Assert.False((await BuildingAsync(buildingId)).IsActive);
        await RunAsync(s => s.GetRequiredService<SetBuildingActive>().ExecuteAsync(buildingId, active: true));

        Assert.Equal([false, true], (await RoomsAsync(buildingId)).Select(r => r.IsActive));
    }

    [LocalDbFact]
    public async Task OnlyEmptyBuildingIsDeleted()
    {
        var empty = await NewBuildingAsync();
        var withRoom = await NewBuildingAsync();
        await SaveRoomAsync(new RoomInput(withRoom, null, "P1", null));

        Assert.True((await RunAsync(s => s.GetRequiredService<DeleteBuilding>().ExecuteAsync(empty))).Succeeded);
        Assert.Equal(AppErrors.InUse, (await RunAsync(s => s.GetRequiredService<DeleteBuilding>().ExecuteAsync(withRoom))).Error);
        Assert.Equal(1, (await BuildingAsync(withRoom)).RoomCount);
    }

    [LocalDbFact]
    public async Task UnusedRoomIsDeleted()
    {
        var buildingId = await NewBuildingAsync();
        var id = (await SaveRoomAsync(new RoomInput(buildingId, null, "D1", null))).Value;

        Assert.True((await RunAsync(s => s.GetRequiredService<DeleteLocation>().ExecuteAsync(id))).Succeeded);
        Assert.Empty(await RoomsAsync(buildingId));
    }

    [LocalDbFact]
    public async Task RoomWithSlotIsNotDeleted()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (_, mainEvent) = await TestData.EditionAsync(db);
        var slot = await TestData.SlotAsync(db, await TestData.AcceptedOfferAsync(db, mainEvent), mainEvent, 20);

        var result = await RunAsync(s => s.GetRequiredService<DeleteLocation>().ExecuteAsync(slot.LocationId));

        Assert.Equal(AppErrors.InUse, result.Error);
    }

    [LocalDbFact]
    public async Task MissingItemsAreReportedAsNotFound()
    {
        Assert.Equal(AppErrors.NotFound, (await SaveBuildingAsync(new BuildingInput(999_999, Unique("Budynek"), null))).Error);
        Assert.Equal(AppErrors.NotFound, (await SaveRoomAsync(new RoomInput(999_999, null, "Z1", null))).Error);
        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<SetBuildingActive>().ExecuteAsync(999_999, false))).Error);
        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<DeleteBuilding>().ExecuteAsync(999_999))).Error);
        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<SetLocationActive>().ExecuteAsync(999_999, false))).Error);
        Assert.Equal(AppErrors.NotFound, (await RunAsync(s => s.GetRequiredService<DeleteLocation>().ExecuteAsync(999_999))).Error);
    }
}
