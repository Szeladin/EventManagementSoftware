using UbbEvents.Application.Common;
using UbbEvents.Application.Configuration;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Tests.Editions;

public sealed class EditionSettingsTests
{
    private readonly FakeDatabase database = new();

    private Edition StoreEdition(int id = 1) =>
        database.Editions.Store(id, Edition.Create("Festiwal Nauki", null, null, null, new DateOnly(2030, 5, 20), new DateOnly(2030, 5, 22)));

    private Task<Result<int>> SaveLocationAsync(TemporaryLocationInput input) =>
        new SaveTemporaryLocation(database, Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task ReservationSettingsChangeWithCurrentVersion()
    {
        var edition = StoreEdition();
        var update = new UpdateReservationSettings(database, Access.Guard(Access.Admin));

        var stale = await update.ExecuteAsync(new ReservationSettingsInput(1, 3, 2, "stara"));
        var saved = await update.ExecuteAsync(new ReservationSettingsInput(1, 3, 2, FakeEditionRepository.CurrentVersion));

        Assert.Equal(AppErrors.Concurrency, stale.Error);
        Assert.True(saved.Succeeded);
        Assert.Equal((3, 2), (edition.ChangeDeadlineDays, edition.ReminderDaysBefore));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task ReservationSettingsOutOfRangeSaveNothing()
    {
        StoreEdition();

        var result = await new UpdateReservationSettings(database, Access.Guard(Access.Admin)).ExecuteAsync(
            new ReservationSettingsInput(1, Edition.MaxSettingDays + 1, 1, FakeEditionRepository.CurrentVersion));

        Assert.Equal(DomainErrors.ValueOutOfRange, result.Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task TemporaryLocationIsAddedToItsEdition()
    {
        StoreEdition();

        var result = await SaveLocationAsync(new TemporaryLocationInput(1, null, " Namiot A ", 40));

        Assert.True(result.Succeeded);
        var location = Assert.Single(database.Locations.Added);
        Assert.Equal((1, "Namiot A", 40), (location.EditionId, location.Name, location.Capacity));
    }

    [Fact]
    public async Task TemporaryNameIsUniqueOnlyWithinEdition()
    {
        StoreEdition(1);
        StoreEdition(2);
        database.Locations.StoreTemporary(1, 10, "Namiot");

        Assert.Equal(AppErrors.DuplicateName, (await SaveLocationAsync(new TemporaryLocationInput(1, null, "namiot", null))).Error);
        Assert.True((await SaveLocationAsync(new TemporaryLocationInput(2, null, "Namiot", null))).Succeeded);
    }

    [Fact]
    public async Task TemporaryLocationNeedsExistingEdition()
    {
        Assert.Equal(AppErrors.NotFound, (await SaveLocationAsync(new TemporaryLocationInput(7, null, "Namiot", null))).Error);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task EachKindOfLocationIsReachedOnlyThroughItsOwnUseCases()
    {
        StoreEdition();
        database.Locations.Store(buildingId: 3, id: 20, "A101");
        var temporary = database.Locations.StoreTemporary(1, 10, "Namiot");
        var admin = Access.Guard(Access.Admin);

        Assert.Equal(AppErrors.NotFound, (await new SetTemporaryLocationActive(database, admin).ExecuteAsync(1, 20, false)).Error);
        Assert.Equal(AppErrors.NotFound, (await new DeleteTemporaryLocation(database, admin).ExecuteAsync(2, 10)).Error);
        Assert.Equal(AppErrors.NotFound, (await new SetLocationActive(database, admin).ExecuteAsync(10, false)).Error);
        Assert.Equal(AppErrors.NotFound, (await new DeleteLocation(database, admin).ExecuteAsync(10)).Error);

        Assert.True((await new SetTemporaryLocationActive(database, admin).ExecuteAsync(1, 10, false)).Succeeded);
        Assert.False(temporary.IsActive);
        Assert.True((await new DeleteTemporaryLocation(database, admin).ExecuteAsync(1, 10)).Succeeded);
        Assert.Same(temporary, Assert.Single(database.Locations.Removed));
    }

    [Fact]
    public async Task AdministratorChangesGlobalSettings()
    {
        var result = await new UpdateAppSettings(database, Access.Guard(Access.Admin)).ExecuteAsync(new AppSettingsItem(14, 12, 36, 60, FakeEditionRepository.CurrentVersion));

        Assert.True(result.Succeeded);
        var settings = database.Settings.Current;
        Assert.Equal((14, 12, 36, 60), (settings.AnonymizationDaysAfterEdition, settings.AuditRetentionMonths, settings.InactiveAccountMonths, settings.InactiveDeletionDays));
    }

    [Fact]
    public async Task GlobalSettingsOutOfRangeSaveNothing()
    {
        var result = await new UpdateAppSettings(database, Access.Guard(Access.Admin)).ExecuteAsync(new AppSettingsItem(0, 12, 36, 60, FakeEditionRepository.CurrentVersion));

        Assert.Equal(DomainErrors.ValueOutOfRange, result.Error);
        Assert.Equal(7, database.Settings.Current.AnonymizationDaysAfterEdition);
        Assert.Equal(0, database.Saves);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("v0")]
    public async Task GlobalSettingsChangedMeanwhileAreNotOverwritten(string? version)
    {
        var result = await new UpdateAppSettings(database, Access.Guard(Access.Admin)).ExecuteAsync(new AppSettingsItem(14, 12, 36, 60, version));

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Equal(7, database.Settings.Current.AnonymizationDaysAfterEdition);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task GlobalSettingsNeedAdministratorWithTwoFactor()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new UpdateAppSettings(database, Access.Guard(Access.AdminWithoutTwoFactor)).ExecuteAsync(new AppSettingsItem(14, 12, 36, 60, FakeEditionRepository.CurrentVersion)));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new UpdateAppSettings(database, Access.Guard(Access.Keeper)).ExecuteAsync(new AppSettingsItem(14, 12, 36, 60, FakeEditionRepository.CurrentVersion)));
        Assert.Equal(0, database.Saves);
    }
}