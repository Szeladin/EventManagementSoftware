using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Audit;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Audit;

[Collection(DatabaseCollection.Name)]
public sealed class AuditLogTests(DatabaseFixture fixture)
{
    [LocalDbFact]
    public async Task EventsAreListedWithNamesAndFilters()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var lastName = $"Audyt{Guid.NewGuid():N}"[..20];
        var user = await TestUsers.CreateAsync(scope.ServiceProvider, "Ewa", lastName);
        var journal = scope.ServiceProvider.GetRequiredService<SignInJournal>();

        await journal.SucceededAsync(user.Id, "Password");
        using (TestActors.AsAdmin(user.Id))
        {
            await scope.ServiceProvider.GetRequiredService<GetAccount>().ExecuteAsync(user.Id);
        }

        var list = scope.ServiceProvider.GetRequiredService<ListAuditEntries>();
        var logins = await list.ExecuteAsync(new AuditFilter(User: lastName, Action: AuditAction.Login), 0, 10);
        var all = await list.ExecuteAsync(new AuditFilter(User: lastName), 0, 10);

        var login = Assert.Single(logins.Items);
        Assert.Equal(($"Ewa {lastName}", $"Ewa {lastName}"), (login.UserName, login.EntityLabel));
        Assert.Equal([new AuditChange("Method", After: "Password")], login.Changes);
        Assert.Equal([AuditAction.ReadPersonalData, AuditAction.Login], all.Items.Select(i => i.Action));
    }
}
