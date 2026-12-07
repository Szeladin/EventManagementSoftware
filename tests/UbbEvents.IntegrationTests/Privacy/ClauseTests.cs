using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Privacy;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Privacy;

[Collection(DatabaseCollection.Name)]
public sealed class ClauseTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task SeededClauseIsInForce()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var clause = await scope.ServiceProvider.GetRequiredService<GetCurrentClause>().ExecuteAsync();

        Assert.NotNull(clause);
        Assert.Contains("Uniwersytet Bielsko-Bialski", clause.ContentPl, StringComparison.Ordinal);
    }
}
