using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Persistence;
using UbbEvents.Domain.Accounts;
using System.Net;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Programme;
using UbbEvents.IntegrationTests.Database;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class ProgramPageTests(AppFactory factory)
{
    private static readonly DateOnly First = new(2091, 5, 20);

    private async Task<(int EditionId, string Title, string OtherTitle)> ArrangeAsync(int terms = 1)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var edition = Edition.Create("Edycja " + Guid.NewGuid().ToString("N")[..10], null, null, null, First, First.AddDays(1));
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, First, First.AddDays(1));
        edition.Publish();
        db.Editions.Add(edition);
        await db.SaveChangesAsync();

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var email = $"{suffix}@test.local";
        var user = TestUsers.Add(db, "Ewa", "Autorka", email);
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Typ " + suffix, null, 10);
        var field = (ScienceField)DictionaryEntry.Create(DictionaryKind.ScienceField, "Dziedzina " + suffix, null, 10);
        var group = (TargetGroup)DictionaryEntry.Create(DictionaryKind.TargetGroup, "Grupa " + suffix, null, 10);
        var building = Building.Create("Budynek " + suffix, null);
        db.Users.Add(user);
        db.AddRange(type, field, group, building);
        await db.SaveChangesAsync();
        var author = user.Id;
        var location = Location.CreatePermanent(building.Id, "Sala " + suffix, null);
        db.Locations.Add(location);
        await db.SaveChangesAsync();
        var title = "Zajecia " + Guid.NewGuid().ToString("N")[..8];
        var other = "Inne " + Guid.NewGuid().ToString("N")[..8];
        for (var i = 0; i < terms; i++)
        {
            var name = i == 0 ? title : other;
            var day = i == 0 ? First : First.AddDays(1);
            var content = new OfferContent(mainEvent.Id, type.Id, null, field.Id, group.Id, name, "Opis.", 15, 1, 20, null, null);
            var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, "Jan", "Kowal", "jan.program@example.com")], [], TestData.Now);
            offer.Submit(type, author, TestData.Now);
            offer.Decide(OfferDecision.Accept, null, "coordinator-1", TestData.Now);
            db.Offers.Add(offer);
            await db.SaveChangesAsync();
            db.Slots.Add(Slot.Plan(offer, mainEvent, new SlotTerm(day, new TimeOnly(8, 0).AddMinutes(i * 15), null, location.Id, 10)));
            offer.FinishPlanning(1, "coordinator-1", TestData.Now);
            await db.SaveChangesAsync();
        }

        return (edition.Id, title, other);
    }

    private async Task<(HttpStatusCode Status, string Html)> GetAsync(string path)
    {
        using var response = await factory.ClientFor().GetAsync(path);
        return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
    }

    [LocalDbFact]
    public async Task GuestSeesTheProgramWithoutLeaderEmail()
    {
        var (id, title, _) = await ArrangeAsync();

        var (status, html) = await GetAsync($"/wydarzenie/{id}");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(title, html, StringComparison.Ordinal);
        Assert.DoesNotContain("jan.program@example.com", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task UnknownPageGivesNotFoundWithMessageAndLink()
    {
        foreach (var url in new[] { "/wydarzenie/2147483647", "/program/zajecia/2147483647", "/program/sciezka/2147483647" })
        {
            var (status, html) = await GetAsync(url);

            Assert.Equal(HttpStatusCode.NotFound, status);
            Assert.Contains("<title>Nie znaleziono strony", html, StringComparison.Ordinal);
            Assert.Contains("Strona o tym adresie nie istnieje", html, StringComparison.Ordinal);
            Assert.Contains("Wróć na stronę główną", html, StringComparison.Ordinal);
            Assert.Equal(html.IndexOf("<h1", StringComparison.Ordinal), html.LastIndexOf("<h1", StringComparison.Ordinal));
        }
    }

    [LocalDbFact]
    public async Task DayFilterComesFromTheAddress()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);

        var (_, html) = await GetAsync($"/wydarzenie/{id}?day={First.AddDays(1):yyyy-MM-dd}");

        Assert.Contains(other, html, StringComparison.Ordinal);
        Assert.DoesNotContain(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task SearchComesFromTheAddress()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);

        var (_, html) = await GetAsync($"/wydarzenie/{id}?q={other}");

        Assert.Contains($">{other}<", html, StringComparison.Ordinal);
        Assert.DoesNotContain(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task BrokenAddressParametersAreIgnored()
    {
        var (id, title, _) = await ArrangeAsync();

        var (status, html) = await GetAsync($"/wydarzenie/{id}?type=abc&group=-1&field=x&unit=99999999999&event=y&day=zzz&page=abc&scope=nic");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task CalendarShowsFirstDayWhenNoneIsChosen()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);

        var (_, html) = await GetAsync($"/wydarzenie/{id}?view=kalendarz");

        Assert.Contains("id=\"program-calendar\"", html, StringComparison.Ordinal);
        Assert.Contains(title, html, StringComparison.Ordinal);
        Assert.DoesNotContain(other, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task CalendarShowsTheChosenDay()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);

        var (_, html) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&day={First.AddDays(1):yyyy-MM-dd}");

        Assert.Contains(other, html, StringComparison.Ordinal);
        Assert.DoesNotContain(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task CalendarWithDayOutsideTheEventFallsBackToFirstDay()
    {
        var (id, title, _) = await ArrangeAsync(terms: 2);

        var (status, html) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&day=2000-01-01");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task UnknownViewShowsTheList()
    {
        var (id, title, _) = await ArrangeAsync();

        var (_, html) = await GetAsync($"/wydarzenie/{id}?view=zzz&layout=zzz");

        Assert.DoesNotContain("id=\"program-calendar\"", html, StringComparison.Ordinal);
        Assert.Contains(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task SearchFormKeepsTheCalendar()
    {
        var (id, _, _) = await ArrangeAsync();

        var (_, html) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&layout=razem");

        Assert.Contains("name=\"view\" value=\"kalendarz\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"layout\" value=\"razem\"", html, StringComparison.Ordinal);
    }

    private async Task<int> OfferIdAsync(string title)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.Offers.Where(o => o.Title == title).Select(o => o.Id).SingleAsync();
    }

    private async Task ChangeEditionAsync(int id, Action<Edition> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        change(await db.Editions.Include(e => e.MainEvents).SingleAsync(e => e.Id == id));
        await db.SaveChangesAsync();
    }

    [LocalDbFact]
    public async Task ActivityShowsLeaderNameTermAndNoEmail()
    {
        var (_, title, _) = await ArrangeAsync();

        var (status, html) = await GetAsync($"/program/zajecia/{await OfferIdAsync(title)}");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(title, html, StringComparison.Ordinal);
        Assert.Contains("Jan Kowal", html, StringComparison.Ordinal);
        Assert.Contains("08:00", html, StringComparison.Ordinal);
        Assert.DoesNotContain("jan.program@example.com", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task CancelledTermShowsTheOrganizerMessage()
    {
        var (id, title, _) = await ArrangeAsync();
        var offerId = await OfferIdAsync(title);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            await db.Slots.Where(s => s.OfferId == offerId).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.Status, SlotStatus.Cancelled)
                .SetProperty(x => x.CancellationMessage, "Burza, zajęcia nie odbędą się."));
        }

        var (_, activity) = await GetAsync($"/program/zajecia/{offerId}");
        var (_, program) = await GetAsync($"/wydarzenie/{id}");

        Assert.Contains("Burza, zajęcia nie odbędą się.", activity, StringComparison.Ordinal);
        Assert.Contains("Burza, zajęcia nie odbędą się.", program, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ActivityTellsWhenOnlyGroupsCanBook()
    {
        var (_, title, _) = await ArrangeAsync();
        var offerId = await OfferIdAsync(title);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            await db.Slots.Where(s => s.OfferId == offerId).ExecuteUpdateAsync(s => s.SetProperty(x => x.AllowedKinds, ReservationKinds.Group));
        }

        var (_, html) = await GetAsync($"/program/zajecia/{offerId}");

        Assert.Contains("Tylko dla grup (szkoły, instytucje)", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Tylko dla osób prywatnych", html, StringComparison.Ordinal);
    }

    private async Task<int> PathAsync(int editionId, string title, string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var offerId = await OfferIdAsync(title);
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offerId);
        var mainEvent = (await db.Editions.Include(e => e.MainEvents).SingleAsync(e => e.Id == editionId)).MainEvents.Single();
        var path = EducationPath.Create(mainEvent, new PathDetails(
            name, null, null, null, First, "Hol", null, PathMode.Exclusive, null, ReservationKinds.Group), [PathTerm.From(slot, mainEvent.Id)]);
        path.AddPoint(new PathPointInput(new TimeOnly(7, 30), new TimeOnly(7, 50), "Powitanie grup", null, null));
        path.Publish();
        db.Paths.Add(path);
        await db.SaveChangesAsync();
        return path.Id;
    }

    [LocalDbFact]
    public async Task GuestSeesThePathWithItsPlan()
    {
        var (id, title, _) = await ArrangeAsync();
        var name = "Ścieżka " + Guid.NewGuid().ToString("N")[..8];
        var pathId = await PathAsync(id, title, name);

        var (programStatus, program) = await GetAsync($"/wydarzenie/{id}");
        var (status, html) = await GetAsync($"/program/sciezka/{pathId}");
        var (missing, _) = await GetAsync("/program/sciezka/2147483647");

        Assert.Equal(HttpStatusCode.OK, programStatus);
        Assert.Contains($"href=\"program/sciezka/{pathId}\"", program, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.True(html.IndexOf("Powitanie grup", StringComparison.Ordinal) < html.IndexOf(title, html.IndexOf("Powitanie grup", StringComparison.Ordinal), StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NotFound, missing);
    }

    [LocalDbFact]
    public async Task CalendarWithPathsChipShowsOnlyActivitiesFromPaths()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);
        await PathAsync(id, title, "Ścieżka " + Guid.NewGuid().ToString("N")[..8]);
        var secondDay = $"{First.AddDays(1):yyyy-MM-dd}";

        var (_, pathDay) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&scope={ProgramView.ScopePaths}");
        var (_, otherDay) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&scope={ProgramView.ScopePaths}&day={secondDay}");
        var (_, allOtherDay) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&day={secondDay}");

        Assert.Contains(title, pathDay, StringComparison.Ordinal);
        Assert.DoesNotContain(other, otherDay, StringComparison.Ordinal);
        Assert.Contains("id=\"calendar-empty\"", otherDay, StringComparison.Ordinal);
        Assert.Contains(other, allOtherDay, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task PathsFollowTheActivityFilters()
    {
        var (id, title, _) = await ArrangeAsync();
        var name = "Ścieżka " + Guid.NewGuid().ToString("N")[..8];
        await PathAsync(id, title, name);
        int? typeId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            typeId = await db.Offers.Where(o => o.Title == title).Select(o => o.ActivityTypeId).SingleAsync();
        }

        var (_, matching) = await GetAsync($"/wydarzenie/{id}?type={typeId}");
        var (_, other) = await GetAsync($"/wydarzenie/{id}?type=2147483647");

        Assert.Contains(name, matching, StringComparison.Ordinal);
        Assert.DoesNotContain(name, other, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task UnknownActivityGivesNotFound()
    {
        var (status, html) = await GetAsync("/program/zajecia/2147483647");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Contains("Nie znaleziono strony", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ActivityOfUnpublishedEditionGivesNotFound()
    {
        var (id, title, _) = await ArrangeAsync();
        await ChangeEditionAsync(id, e => e.Unpublish(0));

        var (status, html) = await GetAsync($"/program/zajecia/{await OfferIdAsync(title)}");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.DoesNotContain("Jan Kowal", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task BreadcrumbHidesTheOnlyEvent()
    {
        var (id, title, _) = await ArrangeAsync();

        var (_, html) = await GetAsync($"/program/zajecia/{await OfferIdAsync(title)}");

        Assert.Contains($"href=\"wydarzenie/{id}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"wydarzenie/{id}?event=", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task BreadcrumbShowsEventWhenThereAreSeveral()
    {
        var (id, title, _) = await ArrangeAsync();
        await ChangeEditionAsync(id, e => e.AddMainEvent("Noc", null, null, null, First, First));

        var (_, html) = await GetAsync($"/program/zajecia/{await OfferIdAsync(title)}");

        Assert.Contains($"wydarzenie/{id}?event=", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ActivityShowsRegistrationDates()
    {
        var (id, title, _) = await ArrangeAsync();
        var closes = TestClock.Today.AddDays(30);
        await ChangeEditionAsync(id, e => e.SetTimeWindow(TimeWindowKind.Registration, closes.AddDays(-60), closes));

        var (_, html) = await GetAsync($"/program/zajecia/{await OfferIdAsync(title)}");

        Assert.Contains("id=\"program-registration\"", html, StringComparison.Ordinal);
        Assert.Contains(closes.ToString("d MMMM yyyy", new System.Globalization.CultureInfo("pl-PL")), html, StringComparison.Ordinal);
    }

    private async Task ReserveAsync(string title, int places)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var offerId = await db.Offers.Where(o => o.Title == title).Select(o => o.Id).SingleAsync();
        await db.Slots.Where(s => s.OfferId == offerId).ExecuteUpdateAsync(s => s.SetProperty(x => x.ReservedPlaces, places));
    }

    [LocalDbFact]
    public async Task PageTellsWhereToFetchLivePlaces()
    {
        var (id, _, _) = await ArrangeAsync();

        var (_, html) = await GetAsync($"/wydarzenie/{id}?scope=wolne");

        Assert.Contains($"data-live-page=\"wydarzenie/{id}/miejsca?scope=wolne\"", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LivePlacesReturnOnlyFragmentsAndAreNotStored()
    {
        var (id, _, _) = await ArrangeAsync();

        using var response = await factory.ClientFor().GetAsync($"/wydarzenie/{id}/miejsca");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("data-live=\"stats\"", html, StringComparison.Ordinal);
        Assert.Contains("data-live=\"t", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<html", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jan.program@example.com", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LivePlacesOfUnknownEditionGiveNotFound()
    {
        var (status, _) = await GetAsync("/wydarzenie/2147483647/miejsca");

        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [LocalDbFact]
    public async Task LivePlacesIgnoreBrokenParameters()
    {
        var (id, _, _) = await ArrangeAsync();

        var (status, html) = await GetAsync($"/wydarzenie/{id}/miejsca?type=abc&group=-1&field=x&unit=99999999999&event=y&day=zzz&scope=nic&view=z&layout=z");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-live=\"t", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LivePlacesAreKeptBrieflyForTheSameParameters()
    {
        var (id, title, _) = await ArrangeAsync();
        var (_, before) = await GetAsync($"/wydarzenie/{id}/miejsca");
        await ReserveAsync(title, 4);

        var (_, same) = await GetAsync($"/wydarzenie/{id}/miejsca");
        var (_, other) = await GetAsync($"/wydarzenie/{id}/miejsca?scope=wolne");

        Assert.Equal(before, same);
        Assert.Contains("6 z 10", other, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LiveCalendarKeepsTheColoursOfThePage()
    {
        var (id, _, _) = await ArrangeAsync();

        var (_, page) = await GetAsync($"/wydarzenie/{id}?view=kalendarz&scope={ProgramView.ScopePaths}");
        var (_, paths) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz&scope={ProgramView.ScopePaths}");
        var (_, all) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz");

        Assert.DoesNotContain("cal-block--type-", page, StringComparison.Ordinal);
        Assert.DoesNotContain("cal-block--type-", paths, StringComparison.Ordinal);
        Assert.Contains("cal-block--type-", all, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LiveCalendarShowsTheChosenDay()
    {
        var (id, title, other) = await ArrangeAsync(terms: 2);

        var (_, first) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz");
        var (_, second) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz&day={First.AddDays(1):yyyy-MM-dd}");

        Assert.Contains(title, first, StringComparison.Ordinal);
        Assert.DoesNotContain(other, first, StringComparison.Ordinal);
        Assert.Contains(other, second, StringComparison.Ordinal);
        Assert.DoesNotContain(title, second, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LiveCalendarWithDayOutsideTheEventShowsFirstDay()
    {
        var (id, title, _) = await ArrangeAsync(terms: 2);

        var (_, html) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz&day=2000-01-01");

        Assert.Contains(title, html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LiveCalendarKeepsColoursOfThePage()
    {
        var (id, _, _) = await ArrangeAsync();

        var (_, byType) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz");
        var (_, byPlaces) = await GetAsync($"/wydarzenie/{id}/miejsca?view=kalendarz&scope=wolne");

        Assert.Contains("cal-block--type-", byType, StringComparison.Ordinal);
        Assert.Contains("cal-block--ok", byPlaces, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LivePlacesWithFreePlacesFilterShowTermThatJustFilledUp()
    {
        var (id, title, _) = await ArrangeAsync();
        await ReserveAsync(title, 10);

        var (_, html) = await GetAsync($"/wydarzenie/{id}/miejsca?scope=wolne");

        Assert.Contains("Brak miejsc", html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task LivePlacesKeepTheLanguage()
    {
        var (id, _, _) = await ArrangeAsync();
        var client = factory.ClientFor();
        client.DefaultRequestHeaders.Add("Cookie", ".AspNetCore.Culture=c%3Den%7Cuic%3Den");

        var polish = (await GetAsync($"/wydarzenie/{id}/miejsca")).Html;
        var english = WebUtility.HtmlDecode(await client.GetStringAsync($"/wydarzenie/{id}/miejsca"));

        Assert.Contains("Wolnych miejsc", polish, StringComparison.Ordinal);
        Assert.Contains("Free places", english, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ListIsPagedAndPageBeyondTheEndShowsTheLast()
    {
        var (id, title, _) = await ArrangeAsync(terms: 25);

        var (_, first) = await GetAsync($"/wydarzenie/{id}");
        var (_, last) = await GetAsync($"/wydarzenie/{id}?page=99");

        Assert.Contains("terms-pager", first, StringComparison.Ordinal);
        Assert.Contains(title, first, StringComparison.Ordinal);
        Assert.DoesNotContain(title, last, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\">2<", last, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task OpenRegistrationShowsBookLinkThatNeedsSignIn()
    {
        var (id, title, _) = await ArrangeAsync();
        int offerId, slotId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await using var db = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            var offer = await db.Offers.SingleAsync(o => o.Title == title);
            (offerId, slotId) = (offer.Id, (await db.Slots.SingleAsync(s => s.OfferId == offer.Id)).Id);
        }

        var (_, closed) = await GetAsync($"/program/zajecia/{offerId}");
        Assert.DoesNotContain($"rezerwacja/{slotId}", closed, StringComparison.Ordinal);

        await using (var work = await factory.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync())
        {
            var edition = (await work.Editions.FindAsync(id))!;
            edition.SetTimeWindow(TimeWindowKind.Registration, TestClock.Today.AddDays(-1), First.AddDays(-1));
            Assert.True((await work.SaveAsync()).Succeeded);
        }

        var (_, open) = await GetAsync($"/program/zajecia/{offerId}");
        Assert.Contains($"href=\"rezerwacja/{slotId}\"", open, StringComparison.Ordinal);

        using var guest = await factory.ClientFor().GetAsync($"/rezerwacja/{slotId}");
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);
        Assert.Contains($"ReturnUrl=%2Frezerwacja%2F{slotId}", guest.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using var signedIn = await factory.ClientFor(new TestUser("u-reserve", [BuiltInRoles.User])).GetAsync($"/rezerwacja/{slotId}");
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    [LocalDbFact]
    public async Task OpenRegistrationShowsPathBookLinkThatNeedsSignIn()
    {
        var (id, title, _) = await ArrangeAsync();
        var pathId = await PathAsync(id, title, "Ścieżka " + Guid.NewGuid().ToString("N")[..8]);

        var (_, closed) = await GetAsync($"/program/sciezka/{pathId}");
        Assert.DoesNotContain($"rezerwacja/sciezka/{pathId}", closed, StringComparison.Ordinal);

        await using (var work = await factory.Services.GetRequiredService<IUnitOfWorkFactory>().BeginAsync())
        {
            var edition = (await work.Editions.FindAsync(id))!;
            edition.SetTimeWindow(TimeWindowKind.Registration, TestClock.Today.AddDays(-1), First.AddDays(-1));
            Assert.True((await work.SaveAsync()).Succeeded);
        }

        var (_, open) = await GetAsync($"/program/sciezka/{pathId}");
        Assert.Contains($"href=\"rezerwacja/sciezka/{pathId}\"", open, StringComparison.Ordinal);

        using var guest = await factory.ClientFor().GetAsync($"/rezerwacja/sciezka/{pathId}");
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);
        Assert.Contains($"ReturnUrl=%2Frezerwacja%2Fsciezka%2F{pathId}", guest.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using var signedIn = await factory.ClientFor(new TestUser("u-reserve", [BuiltInRoles.User])).GetAsync($"/rezerwacja/sciezka/{pathId}");
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    [LocalDbFact]
    public async Task MyBookingsAreInTheMenuAndNeedSignIn()
    {
        var (_, guestHome) = await GetAsync("/");
        Assert.DoesNotContain("href=\"reservations\"", guestHome, StringComparison.Ordinal);

        using var guest = await factory.ClientFor().GetAsync("/reservations");
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);
        Assert.Contains("ReturnUrl=%2Freservations", guest.Headers.Location!.OriginalString, StringComparison.Ordinal);

        var user = factory.ClientFor(new TestUser("u-mine", [BuiltInRoles.User]));
        using var home = await user.GetAsync("/");
        Assert.Contains("href=\"reservations\"", await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var page = await user.GetAsync("/reservations");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
    }

    [LocalDbFact]
    public async Task CalendarFileNeedsSignInAndShowsOnlyOwnBookings()
    {
        using var guest = await factory.ClientFor().GetAsync("/reservations/kalendarz");
        Assert.Equal(HttpStatusCode.Redirect, guest.StatusCode);

        var user = factory.ClientFor(new TestUser("u-calendar", [BuiltInRoles.User]));
        using var all = await user.GetAsync("/reservations/kalendarz");
        using var missing = await user.GetAsync("/reservations/kalendarz/2147483647");

        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.Equal("text/calendar", all.Content.Headers.ContentType?.MediaType);
        Assert.Equal("rezerwacje.ics", all.Content.Headers.ContentDisposition?.FileName);
        Assert.StartsWith("BEGIN:VCALENDAR", await all.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private PlacesChanges Changes => factory.Services.GetRequiredService<PlacesChanges>();

    [LocalDbFact]
    public async Task ChangeOfPlacesMakesLivePlacesFresh()
    {
        var (id, title, _) = await ArrangeAsync();
        await GetAsync($"/wydarzenie/{id}/miejsca");
        await ReserveAsync(title, 4);

        Changes.Notify();

        Assert.Contains("6 z 10", (await GetAsync($"/wydarzenie/{id}/miejsca")).Html, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task ActivityHasItsLivePlaces()
    {
        var (_, title, _) = await ArrangeAsync();
        var offerId = await OfferIdAsync(title);

        var (_, page) = await GetAsync($"/program/zajecia/{offerId}");
        var (status, fragment) = await GetAsync($"/program/zajecia/{offerId}/miejsca");
        var (missing, _) = await GetAsync("/program/zajecia/2147483647/miejsca");

        Assert.Contains($"data-live-page=\"program/zajecia/{offerId}/miejsca\"", page, StringComparison.Ordinal);
        Assert.Contains("data-live=\"activity\"", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-live=\"activity\"", fragment, StringComparison.Ordinal);
        Assert.Contains("10 z 10", fragment, StringComparison.Ordinal);
        Assert.DoesNotContain("<html", fragment, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.NotFound, missing);
    }

    [LocalDbFact]
    public async Task UnknownPathHasNoLivePlaces()
    {
        var (status, _) = await GetAsync("/program/sciezka/2147483647/miejsca");

        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [LocalDbFact]
    public async Task StreamStaysOpenAndIsNotBuffered()
    {
        var stream = factory.Services.GetRequiredService<PlacesStream>();
        var before = stream.Connections;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using (var response = await factory.ClientFor().GetAsync(
            new Uri(PlacesStream.Path, UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, stop.Token))
        {
            await using var body = await response.Content.ReadAsStreamAsync(stop.Token);
            using var reader = new StreamReader(body);

            Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
            Assert.Equal("no", Assert.Single(response.Headers.GetValues("X-Accel-Buffering")));
            Assert.Equal("event: alive", await reader.ReadLineAsync(stop.Token));
            Assert.Equal(before + 1, stream.Connections);
        }

        while (stream.Connections != before)
        {
            await Task.Delay(50, stop.Token);
        }
    }

    [LocalDbFact]
    public async Task CommittedChangeOfSlotIsSignalledOnce()
    {
        var (_, title, _) = await ArrangeAsync();
        var before = Changes.Version;
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var offerId = await OfferIdAsync(title);
        var slot = await db.Slots.SingleAsync(s => s.OfferId == offerId);

        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            db.Entry(slot).Property(s => s.ReservedPlaces).CurrentValue = 2;
            await db.SaveChangesAsync();
            db.Entry(slot).Property(s => s.ReservedPlaces).CurrentValue = 3;
            await db.SaveChangesAsync();
            Assert.Equal(before, Changes.Version);
            await transaction.CommitAsync();
        }

        Assert.Equal(before + 1, Changes.Version);
        db.Entry(slot).Property(s => s.ReservedPlaces).CurrentValue = 4;
        await db.SaveChangesAsync();
        Assert.Equal(before + 2, Changes.Version);
    }

    [LocalDbFact]
    public async Task ChangeOfTimeWindowIsSignalled()
    {
        var (editionId, _, _) = await ArrangeAsync();
        var before = Changes.Version;
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var edition = await db.Editions.Include(e => e.TimeWindows).SingleAsync(e => e.Id == editionId);

        edition.SetTimeWindow(TimeWindowKind.Registration, First.AddDays(-10), First.AddDays(-1));
        await db.SaveChangesAsync();
        Assert.Equal(before + 1, Changes.Version);

        edition.SetTimeWindow(TimeWindowKind.Registration, First.AddDays(-10), First.AddDays(-2));
        await db.SaveChangesAsync();
        Assert.Equal(before + 2, Changes.Version);
    }

    [LocalDbFact]
    public async Task RolledBackAndOtherChangesAreSilent()
    {
        var (_, title, _) = await ArrangeAsync();
        var before = Changes.Version;
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var offerId = await OfferIdAsync(title);
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            var slot = await db.Slots.SingleAsync(s => s.OfferId == offerId);
            db.Entry(slot).Property(s => s.ReservedPlaces).CurrentValue = 2;
            await db.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        await using var other = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        other.Add(Building.Create("Inny " + Guid.NewGuid().ToString("N")[..8], null));
        await other.SaveChangesAsync();

        Assert.Equal(before, Changes.Version);
    }
}
