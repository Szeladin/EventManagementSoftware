using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Programme;

[Collection(DatabaseCollection.Name)]
public sealed class ProgramQueriesTests(DatabaseFixture fixture)
{
    private static readonly DateOnly Today = new(2030, 3, 1);

    private IProgramQueries Queries => fixture.Services.GetRequiredService<IProgramQueries>();

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static async Task<(Edition Edition, MainEvent MainEvent, Offer Offer, Slot Slot)> PublishedAsync(AppDbContext db)
    {
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        edition.Publish();
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        var slot = await TestData.SlotAsync(db, offer, mainEvent, 10);
        offer.FinishPlanning(1, "coordinator-1", TestData.Now);
        await db.SaveChangesAsync();
        return (edition, mainEvent, offer, slot);
    }

    [LocalDbFact]
    public async Task ProgramHasScheduledTermWithNamesAndRegistrationState()
    {
        await using var db = await DbAsync();
        var (edition, _, offer, slot) = await PublishedAsync(db);
        edition.SetTimeWindow(TimeWindowKind.Registration, Today.AddDays(-1), Today.AddDays(1));
        await db.SaveChangesAsync();

        var source = await Queries.GetAsync(edition.Id, Today);

        Assert.NotNull(source);
        Assert.Equal(Domain.Editions.TimeWindowState.Open, source.Registration);
        var term = Assert.Single(source.Terms);
        Assert.Equal((slot.Id, offer.Id, "Drukowanie 3D", "Warsztat"), (term.SlotId, term.OfferId, term.Title, term.ActivityTypeNamePl));
        Assert.NotNull(term.BuildingName);
        Assert.Contains(source.ActivityTypes, t => t.Id == offer.ActivityTypeId);
    }

    [LocalDbFact]
    public async Task AcceptedOfferIsNotInTheProgram()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent) = await TestData.EditionAsync(db);
        edition.Publish();
        var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
        await TestData.SlotAsync(db, offer, mainEvent, 10);

        var source = await Queries.GetAsync(edition.Id, Today);

        Assert.Empty(source!.Terms);
        Assert.Null(await Queries.ActivityAsync(offer.Id, Today));
    }

    [LocalDbFact]
    public async Task UnpublishedEditionIsHidden()
    {
        await using var db = await DbAsync();
        var (edition, _, offer, _) = await PublishedAsync(db);
        edition.Unpublish(0);
        await db.SaveChangesAsync();

        Assert.Null(await Queries.GetAsync(edition.Id, Today));
        Assert.Null(await Queries.ActivityAsync(offer.Id, Today));
    }

    [LocalDbFact]
    public async Task FinishedEditionDisappearsTheDayAfterItsEnd()
    {
        await using var db = await DbAsync();
        var (edition, _, offer, _) = await PublishedAsync(db);

        Assert.NotNull(await Queries.GetAsync(edition.Id, TestData.LastDay));
        Assert.Null(await Queries.GetAsync(edition.Id, TestData.LastDay.AddDays(1)));
        Assert.Null(await Queries.ActivityAsync(offer.Id, TestData.LastDay.AddDays(1)));
    }

    [LocalDbFact]
    public async Task ActivityShowsLeadersNamesWithoutEmail()
    {
        await using var db = await DbAsync();
        var (_, _, offer, slot) = await PublishedAsync(db);

        var activity = await Queries.ActivityAsync(offer.Id, Today);

        Assert.NotNull(activity);
        Assert.Equal(["Anna Nowak"], activity.Leaders);
        Assert.DoesNotContain(activity.Leaders, l => l.Contains('@', StringComparison.Ordinal));
        Assert.Equal(slot.Id, Assert.Single(activity.Terms).SlotId);
        Assert.True(activity.OneEvent);
    }

    [LocalDbFact]
    public async Task CurrentEditionsShowOnlyPublishedUntilTheirEnd()
    {
        await using var db = await DbAsync();
        var (published, _) = await TestData.EditionAsync(db);
        var (draft, _) = await TestData.EditionAsync(db);
        published.Publish();
        published.SetTimeWindow(TimeWindowKind.OfferSubmission, Today.AddDays(-1), Today.AddDays(5));
        await db.SaveChangesAsync();

        var current = await Queries.CurrentEditionsAsync(Today);
        var afterEnd = await Queries.CurrentEditionsAsync(TestData.LastDay.AddDays(1));

        var item = Assert.Single(current, e => e.Id == published.Id);
        Assert.Equal(Today.AddDays(5), item.OffersOpenUntil);
        Assert.Single(item.MainEvents);
        Assert.DoesNotContain(current, e => e.Id == draft.Id);
        Assert.DoesNotContain(afterEnd, e => e.Id == published.Id);
    }

    [LocalDbFact]
    public async Task ClosedOfferWindowIsNotAdvertised()
    {
        await using var db = await DbAsync();
        var (edition, _) = await TestData.EditionAsync(db);
        edition.Publish();
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, Today.AddDays(-5), Today.AddDays(-1));
        await db.SaveChangesAsync();

        var item = Assert.Single(await Queries.CurrentEditionsAsync(Today), e => e.Id == edition.Id);

        Assert.Null(item.OffersOpenUntil);
    }

    [LocalDbFact]
    public async Task TermInPublishedPathIsMarked()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent, _, slot) = await PublishedAsync(db);
        var details = new PathDetails("Ścieżka", null, null, null, TestData.FirstDay, null, null, PathMode.Exclusive, null, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, [PathTerm.From(slot, mainEvent.Id)]);
        db.Paths.Add(path);
        await db.SaveChangesAsync();

        Assert.False(Assert.Single((await Queries.GetAsync(edition.Id, Today))!.Terms).InPath);

        path.Publish();
        await db.SaveChangesAsync();

        Assert.True(Assert.Single((await Queries.GetAsync(edition.Id, Today))!.Terms).InPath);
    }

    [LocalDbFact]
    public async Task PublishedPathIsInTheProgramWithItsPlan()
    {
        await using var db = await DbAsync();
        var (edition, mainEvent, offer, slot) = await PublishedAsync(db);
        slot.RecountPlaces(4);
        var details = new PathDetails(
            "Ścieżka druku", null, null, null, TestData.FirstDay, "Hol", new TimeOnly(9, 15), PathMode.Limited, 8, ReservationKinds.Group);
        var path = EducationPath.Create(mainEvent, details, [PathTerm.From(slot, mainEvent.Id)]);
        path.AddPoint(new PathPointInput(new TimeOnly(9, 30), new TimeOnly(10, 0), "Powitanie", "Welcome", "Hol"));
        db.Paths.Add(path);
        await db.SaveChangesAsync();

        Assert.Empty((await Queries.GetAsync(edition.Id, Today))!.Paths);
        Assert.Null(await Queries.PathAsync(path.Id, Today));

        path.Publish();
        await db.SaveChangesAsync();

        var listed = Assert.Single((await Queries.GetAsync(edition.Id, Today))!.Paths);
        Assert.Equal((path.Id, 6, new TimeOnly(10, 0), new TimeOnly(11, 30), 1), (listed.Id, listed.FreePlaces, listed.StartTime, listed.EndTime, listed.Activities));
        var page = (await Queries.PathAsync(path.Id, Today))!;
        Assert.Equal(edition.Id, page.Edition.Id);
        Assert.Equal([(PlanItemKind.Point, "Powitanie"), (PlanItemKind.Activity, "Drukowanie 3D")], page.Plan.Select(i => (i.Kind, i.NamePl)));
        Assert.Equal(offer.Id, page.Plan[1].OfferId);
        Assert.Equal("Ścieżka druku", Assert.Single((await Queries.ActivityAsync(offer.Id, Today))!.Paths[slot.Id]).NamePl);

        path.Cancel(null);
        await db.SaveChangesAsync();

        Assert.Empty((await Queries.GetAsync(edition.Id, Today))!.Paths);
        Assert.Null(await Queries.PathAsync(path.Id, Today));
        Assert.False((await Queries.ActivityAsync(offer.Id, Today))!.Paths.ContainsKey(slot.Id));
    }
}