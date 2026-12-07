using UbbEvents.Application.Common;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;

namespace UbbEvents.Application.Tests.Locations;

public sealed class LocationUseCaseTests
{
    private readonly FakeDatabase database = new();

    private Task<Result<int>> SaveRoomAsync(RoomInput input) => new SaveRoom(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task NewBuildingIsAddedAndSaved()
    {
        var result = await new SaveBuilding(database, Access.Guard(Access.Admin)).ExecuteAsync(new BuildingInput(null, " Budynek C ", "ul. Willowa 2"));

        Assert.True(result.Succeeded);
        Assert.Equal("Budynek C", Assert.Single(database.Buildings.Added).Name);
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task TakenBuildingNameIsRejectedWithoutSaving()
    {
        database.Buildings.Store(1, "Budynek L");

        var result = await new SaveBuilding(database, Access.Guard(Access.Admin)).ExecuteAsync(new BuildingInput(null, "budynek l", null));

        Assert.Equal(AppErrors.DuplicateName, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task RoomNeedsExistingBuilding()
    {
        Assert.Equal(AppErrors.NotFound, (await SaveRoomAsync(new RoomInput(7, null, "S1", null))).Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task RoomNameIsCheckedWithinItsBuilding()
    {
        database.Buildings.Store(1, "Budynek A");
        database.Buildings.Store(2, "Budynek B");
        database.Locations.Store(1, 10, "S1");

        Assert.Equal(AppErrors.DuplicateName, (await SaveRoomAsync(new RoomInput(1, null, " s1 ", null))).Error);
        Assert.True((await SaveRoomAsync(new RoomInput(2, null, "S1", null))).Succeeded);
    }

    [Fact]
    public async Task RoomFromAnotherBuildingIsNotFound()
    {
        database.Buildings.Store(1, "Budynek A");
        database.Buildings.Store(2, "Budynek B");
        database.Locations.Store(1, 10, "S1");

        Assert.Equal(AppErrors.NotFound, (await SaveRoomAsync(new RoomInput(2, 10, "S1", 20))).Error);
    }

    [Fact]
    public async Task CapacityOutOfRangeReturnsItsCodeAndSavesNothing()
    {
        database.Buildings.Store(1, "Budynek A");

        var result = await SaveRoomAsync(new RoomInput(1, null, "Hala", 0));

        Assert.Equal(DomainErrors.ValueOutOfRange, result.Error);
        Assert.Empty(database.Locations.Added);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task RoomCapacityIsUpdated()
    {
        database.Buildings.Store(1, "Budynek H");
        var room = database.Locations.Store(1, 10, "H5");

        Assert.True((await SaveRoomAsync(new RoomInput(1, 10, "H5", 80))).Succeeded);
        Assert.Equal(80, room.Capacity);
    }

    [Fact]
    public async Task HidingBuildingLeavesRoomsAlone()
    {
        var building = database.Buildings.Store(1, "Budynek H");
        var room = database.Locations.Store(1, 10, "H5");

        await new SetBuildingActive(database, Access.Guard(Access.Admin)).ExecuteAsync(1, active: false);

        Assert.False(building.IsActive);
        Assert.True(room.IsActive);
    }

    [Fact]
    public async Task BuildingWithRoomsComesBackInUse()
    {
        database.Buildings.Store(1, "Budynek H");
        database.NextSave = Result.Fail(AppErrors.InUse);

        Assert.Equal(AppErrors.InUse, (await new DeleteBuilding(database, Access.Guard(Access.Admin)).ExecuteAsync(1)).Error);
    }

    [Fact]
    public async Task RoomIsHiddenAndDeleted()
    {
        var room = database.Locations.Store(1, 10, "H5");

        Assert.True((await new SetLocationActive(database, Access.Guard(Access.Admin)).ExecuteAsync(10, active: false)).Succeeded);
        Assert.True((await new DeleteLocation(database, Access.Guard(Access.Admin)).ExecuteAsync(10)).Succeeded);

        Assert.False(room.IsActive);
        Assert.Same(room, Assert.Single(database.Locations.Removed));
    }
}
