using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeDatabaseTests
{
    private readonly FakeDatabase database = new();

    private static readonly EmailMessage Message = new("a@test.local", null, "Temat", "x", "x");

    [Fact]
    public async Task FailedTransactionLeavesNothingBehind()
    {
        database.Reservations.FreePlaces[1] = 5;
        database.Images.Used.Add(Guid.Empty);

        var result = await database.TransactionAsync(async work =>
        {
            Assert.True(await work.Reservations.TryTakeSlotPlacesAsync(1, 2));
            work.Emails.Enqueue(Message, DateTimeOffset.UnixEpoch);
            database.Images.Used.Clear();
            Assert.True((await work.SaveAsync()).Succeeded);
            return Result.Fail(AppErrors.NotFound);
        });

        Assert.Equal(AppErrors.NotFound, result.Error);
        Assert.Equal(5, database.Reservations.FreePlaces[1]);
        Assert.Empty(database.Emails.Queued);
        Assert.Single(database.Images.Used);
    }

    [Fact]
    public async Task BrokenTransactionLeavesNothingBehind()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.SerializableAsync(work =>
        {
            work.Emails.Enqueue(Message, DateTimeOffset.UnixEpoch);
            throw new InvalidOperationException();
        }));

        Assert.Empty(database.Emails.Queued);
    }

    [Fact]
    public async Task FailedSaveDropsOnlyWhatWasNotSaved()
    {
        await using var work = await database.BeginAsync();
        work.Emails.Enqueue(Message, DateTimeOffset.UnixEpoch);
        await work.SaveAsync();
        work.Dictionaries.Add(DictionaryEntry.Create(DictionaryKind.Unit, "Wydział", null, 1));
        database.NextSave = Result.Fail(AppErrors.Concurrency);

        Assert.False((await work.SaveAsync()).Succeeded);

        Assert.Single(database.Emails.Queued);
        Assert.Empty(database.Dictionaries.Added);
    }

    [Fact]
    public async Task PlacesNeverTakenCannotBeReturned()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.Reservations.ReturnSlotPlacesAsync(1, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.Reservations.ReturnPathPlacesAsync(1, 1, []));
    }
}
