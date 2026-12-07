using UbbEvents.Application.Accounts;
using UbbEvents.Application.Common;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class CoordinatorScopeTests
{
    private readonly FakeDatabase database = new();
    private readonly FakeDirectory directory = new();

    public CoordinatorScopeTests()
    {
        directory.Add("anna", BuiltInRoles.User, BuiltInRoles.Coordinator);
        var edition = Edition.Create("Festiwal Nauki", null, null, null, new DateOnly(2030, 5, 20), new DateOnly(2030, 5, 22));
        edition.AddMainEvent("Piknik", null, null, null, new DateOnly(2030, 5, 20), new DateOnly(2030, 5, 20)).WithId(5);
        database.Editions.Store(1, edition);
        database.Dictionaries.Store(DictionaryKind.Unit, 3, "Wydział Nauk o Zdrowiu");
    }

    private Task<Result<int>> AddAsync(CoordinatorScopeInput input, AccessGuard? guard = null) =>
        new AddCoordinatorScope(database, directory, guard ?? Access.Guard(Access.Admin)).ExecuteAsync(input);

    [Fact]
    public async Task EventScopeHasNoEditionNumber()
    {
        var result = await AddAsync(new CoordinatorScopeInput("anna", 1, MainEventId: 5, UnitId: null));

        Assert.True(result.Succeeded);
        var scope = Assert.Single(database.Scopes.Added);
        Assert.Equal(("anna", (int?)5, (int?)null, (int?)null), (scope.UserId, scope.MainEventId, scope.EditionId, scope.UnitId));
        Assert.Equal(1, database.Saves);
    }

    [Fact]
    public async Task UnitScopeBelongsToEdition()
    {
        var result = await AddAsync(new CoordinatorScopeInput("anna", 1, MainEventId: null, UnitId: 3));

        Assert.True(result.Succeeded);
        var scope = Assert.Single(database.Scopes.Added);
        Assert.Equal(((int?)1, (int?)3, (int?)null), (scope.EditionId, scope.UnitId, scope.MainEventId));
    }

    [Fact]
    public async Task SameScopeTwiceIsRejected()
    {
        await AddAsync(new CoordinatorScopeInput("anna", 1, 5, null));

        var again = await AddAsync(new CoordinatorScopeInput("anna", 1, 5, null));

        Assert.Equal(AppErrors.ScopeExists, again.Error);
        Assert.Single(database.Scopes.Added);
    }

    [Theory]
    [InlineData("anna", 1, 9, null)]
    [InlineData("anna", 1, null, 9)]
    [InlineData("anna", 1, 5, 3)]
    [InlineData("anna", 1, null, null)]
    [InlineData("anna", 2, 5, null)]
    [InlineData("nikt", 1, 5, null)]
    public async Task UnknownTargetOrAccountIsNotFound(string userId, int editionId, int? mainEventId, int? unitId)
    {
        var result = await AddAsync(new CoordinatorScopeInput(userId, editionId, mainEventId, unitId));

        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.Empty(database.Scopes.Added);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ScopeIsRemovedOnlyFromItsAccount()
    {
        var scope = database.Scopes.Store(7, CoordinatorScope.ForMainEvent("anna", 5));
        var remove = new RemoveCoordinatorScope(database, Access.Guard(Access.Admin));

        Assert.Equal(AppErrors.NotFound, (await remove.ExecuteAsync("ktos-inny", 7)).Error);
        Assert.True((await remove.ExecuteAsync("anna", 7)).Succeeded);
        Assert.Same(scope, Assert.Single(database.Scopes.Removed));
    }

    [Fact]
    public async Task OnlyAdministratorWithTwoFactorAssignsScopes()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            AddAsync(new CoordinatorScopeInput("anna", 1, 5, null), Access.Guard(Access.AdminWithoutTwoFactor)));
        Assert.Empty(database.Scopes.Added);
    }
}