using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class HomePageTests(AppFactory factory)
{
    private async Task<Edition> EditionAsync(bool publish, params string[] events)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        await using (db)
        {
            var first = new DateOnly(2090, 5, 20);
            var edition = Edition.Create("Edycja " + Guid.NewGuid().ToString("N")[..10], null, null, null, first, first.AddDays(2));
            foreach (var name in events)
            {
                edition.AddMainEvent(name, null, null, null, first, first.AddDays(2));
            }

            if (publish)
            {
                edition.Publish();
            }

            db.Editions.Add(edition);
            await db.SaveChangesAsync();
            return edition;
        }
    }

    private async Task<string> HomeAsync()
    {
        using var response = await factory.ClientFor().GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    [LocalDbFact]
    public async Task GuestSeesPublishedEditionWithLinkToItsProgram()
    {
        var edition = await EditionAsync(publish: true, "Piknik");

        var html = await HomeAsync();

        Assert.Contains(edition.NamePl, html, StringComparison.Ordinal);
        Assert.Contains($"href=\"wydarzenie/{edition.Id}\"", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LayoutTextsFollowTheLanguage()
    {
        var pl = await HomeAsync();
        using var client = factory.ClientFor();
        client.DefaultRequestHeaders.Add("Cookie", ".AspNetCore.Culture=c%3Den%7Cuic%3Den");
        var en = WebUtility.HtmlDecode(await client.GetStringAsync("/"));

        foreach (var (key, polish, english) in new[]
        {
            ("logo", "alt=\"Uniwersytet Bielsko-Bialski\"", "alt=\"University of Bielsko-Biala\""),
            ("język", "aria-label=\"Język strony\"", "aria-label=\"Page language\""),
            ("połączenie", "Łączenie z serwerem…", "Connecting to the server…"),
            ("ponów", "Spróbuj ponownie", "Try again"),
            ("zamknij", "aria-label=\"Zamknij komunikat\"", "aria-label=\"Close message\""),
            ("pomiń", "class=\"skip-link\"", "class=\"skip-link\""),
        })
        {
            Assert.True(pl.Contains(polish, StringComparison.Ordinal), key);
            Assert.True(en.Contains(english, StringComparison.Ordinal), key);
        }

        Assert.DoesNotContain("Rejoin", pl, StringComparison.Ordinal);
        Assert.Equal(2, pl.Split("alt=\"Uniwersytet Bielsko-Bialski\"").Length - 1);

        using var admin = factory.ClientFor(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true));
        var panel = await admin.GetStringAsync("/admin");
        Assert.Contains("class=\"skip-link\" href=\"admin#main-content\"", panel, StringComparison.Ordinal);
        Assert.Contains("id=\"clause-warning\"", panel, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task PrivacyPageNamesTheLoginCookies()
    {
        var html = await factory.ClientFor().GetStringAsync("/privacy");

        Assert.Contains("<code>.AspNetCore.Identity.Application</code>", html, StringComparison.Ordinal);
        Assert.Contains("<code>Identity.TwoFactorUserId</code>", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task FooterLeadsToTheAccessibilityStatementInBothLanguages()
    {
        Assert.Contains("href=\"dostepnosc\"", await HomeAsync(), StringComparison.Ordinal);

        using var client = factory.ClientFor();
        var pl = WebUtility.HtmlDecode(await client.GetStringAsync("/dostepnosc"));
        client.DefaultRequestHeaders.Add("Cookie", ".AspNetCore.Culture=c%3Den%7Cuic%3Den");
        var en = WebUtility.HtmlDecode(await client.GetStringAsync("/dostepnosc"));

        Assert.Contains("Procedura wnioskowo-skargowa", pl, StringComparison.Ordinal);
        Assert.Contains("Request and complaint procedure", en, StringComparison.Ordinal);
        Assert.All([pl, en], page => Assert.DoesNotContain("Accessibility.", page, StringComparison.Ordinal));
        foreach (var id in new[]
        {
            "a11y-deklaracja", "a11y-url", "a11y-data-publikacja", "a11y-data-aktualizacja", "a11y-status", "a11y-ocena",
            "a11y-data-sporzadzenie", "a11y-kontakt", "a11y-osoba", "a11y-email", "a11y-telefon", "a11y-procedura", "a11y-architektura",
        })
        {
            Assert.Contains($"id=\"{id}\"", pl, StringComparison.Ordinal);
        }
    }

    [LocalDbFact]
    public async Task DraftEditionIsNotShown()
    {
        var edition = await EditionAsync(publish: false, "Piknik");

        Assert.DoesNotContain(edition.NamePl, await HomeAsync(), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task EventLinksAppearOnlyWithSeveralEvents()
    {
        var one = await EditionAsync(publish: true, "Piknik");
        var two = await EditionAsync(publish: true, "Piknik", "Noc");
        var second = two.MainEvents.First();

        var html = await HomeAsync();

        Assert.Contains($"wydarzenie/{two.Id}?event={second.Id}", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"wydarzenie/{one.Id}?event=", html, StringComparison.Ordinal);
    }
}