using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Tests.Accounts;

public sealed class PersonalDataTests
{
    private readonly FakeDirectory directory = new();
    private readonly FakeDatabase database = new();

    private Task<Result<PersonalData>> GetAsync(string userId) =>
        new GetPersonalData(directory, database, new FakeTimeProvider(), Access.As(userId)).ExecuteAsync();

    [Fact]
    public async Task OwnDataIsReturnedAndDownloadRecorded()
    {
        directory.Add("user-7");

        var result = await GetAsync("user-7");

        Assert.Equal("user-7@test.local", result.Value!.Account["Email"]);
        var entry = Assert.Single(database.AuditLog.Entries);
        Assert.Equal(("user-7", "user-7", AuditAction.Export), (entry.UserId, entry.EntityId, entry.Action));
        Assert.Equal(AuditEntities.Account, entry.EntityType);
    }

    [Fact]
    public async Task DataIsNotReturnedWhenDownloadCannotBeRecorded()
    {
        directory.Add("user-7");
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        var result = await GetAsync("user-7");

        Assert.Equal(AppErrors.Concurrency, result.Error);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task MissingAccountIsNotFoundAndNotRecorded()
    {
        var result = await GetAsync("nieznane");

        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.Empty(database.AuditLog.Entries);
    }
}
