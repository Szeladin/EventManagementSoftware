using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Notifications;

[Collection(DatabaseCollection.Name)]
public sealed class EmailTemplateStoreTests(DatabaseFixture fixture)
{
    private async Task<T> AsAdminAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin("admin");
        return await action(scope.ServiceProvider);
    }

    [LocalDbFact]
    public async Task TemplateIsSavedReadAndResetPerLanguage()
    {
        const string kind = EmailKinds.WaitlistExpired;
        var content = new EmailTemplateContent("Koniec listy: {Tytuł}", "Lista zamknięta", "Zapisy na {Tytuł} się skończyły.", "Moje rezerwacje", "Do zobaczenia.");
        var queries = fixture.Services.GetRequiredService<IEmailTemplateQueries>();

        Assert.True((await AsAdminAsync(s => s.GetRequiredService<SaveEmailTemplate>().ExecuteAsync(new EmailTemplateInput(kind, Language.Pl, content)))).Succeeded);
        var created = (await queries.GetAsync(kind, Language.Pl))!;
        Assert.Equal(content, created.Content);
        Assert.True((await AsAdminAsync(s => s.GetRequiredService<SaveEmailTemplate>().ExecuteAsync(
            new EmailTemplateInput(kind, Language.Pl, content with { Title = "Lista oczekujących zamknięta" }, created.RowVersion)))).Succeeded);
        Assert.Equal(AppErrors.Concurrency, (await AsAdminAsync(s => s.GetRequiredService<SaveEmailTemplate>().ExecuteAsync(
            new EmailTemplateInput(kind, Language.Pl, content, created.RowVersion)))).Error);
        Assert.Equal(AppErrors.Concurrency, (await AsAdminAsync(s =>
            s.GetRequiredService<ResetEmailTemplate>().ExecuteAsync(kind, Language.Pl, created.RowVersion))).Error);

        Assert.Equal(content with { Title = "Lista oczekujących zamknięta" }, await queries.FindAsync(kind, Language.Pl));
        Assert.Null(await queries.FindAsync(kind, Language.En));
        Assert.Single(await queries.ListAsync(), r => r.Kind == kind);

        var current = (await queries.GetAsync(kind, Language.Pl))!.RowVersion;
        Assert.True((await AsAdminAsync(s => s.GetRequiredService<ResetEmailTemplate>().ExecuteAsync(kind, Language.Pl, current))).Succeeded);
        Assert.Null(await queries.FindAsync(kind, Language.Pl));
    }
}