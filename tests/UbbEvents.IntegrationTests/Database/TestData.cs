using Microsoft.EntityFrameworkCore;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.IntegrationTests.Database;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2030, 3, 1, 10, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly FirstDay = new(2030, 5, 20);
    public static readonly DateOnly LastDay = new(2030, 5, 22);

    public static async Task<string> AdminIdAsync(AppDbContext db) =>
        await db.Users.Where(u => u.Email == DatabaseFixture.AdminEmail).Select(u => u.Id).SingleAsync();

    public static async Task<(Edition Edition, MainEvent MainEvent)> EditionAsync(AppDbContext db)
    {
        var edition = Edition.Create("Festiwal testowy " + Guid.NewGuid().ToString("N")[..8], null, null, null, FirstDay, LastDay);
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, FirstDay, LastDay);
        db.Editions.Add(edition);
        await db.SaveChangesAsync();
        return (edition, mainEvent);
    }

    public static async Task<Offer> AcceptedOfferAsync(AppDbContext db, MainEvent mainEvent)
    {
        var author = await AdminIdAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var field = await db.ScienceFields.OrderBy(x => x.Id).FirstAsync();
        var group = await db.TargetGroups.OrderBy(x => x.Id).FirstAsync();
        var equipment = await db.EquipmentTypes.OrderBy(x => x.Id).FirstAsync();

        var content = new OfferContent(
            mainEvent.Id, type.Id, null, field.Id, group.Id, "Drukowanie 3D", "Projekt i wydruk prostego elementu.",
            90, 2, 20, null, null);
        var offer = Offer.Create(
            author, content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna.nowak@example.com")],
            [new OfferEquipmentData(equipment.Id, 2)], Now);
        offer.Submit(type, author, Now);
        offer.Decide(OfferDecision.Accept, null, "coordinator-1", Now);

        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer;
    }

    public static async Task<Slot> SlotAsync(AppDbContext db, Offer offer, MainEvent mainEvent, int capacity)
    {
        var building = await db.Buildings.OrderBy(b => b.Id).FirstAsync();
        var location = Location.CreatePermanent(building.Id, "Sala " + Guid.NewGuid().ToString("N")[..10], null);
        db.Locations.Add(location);
        await db.SaveChangesAsync();
        var slot = Slot.Plan(offer, mainEvent, new SlotTerm(FirstDay, new TimeOnly(10, 0), null, location.Id, capacity));
        db.Slots.Add(slot);
        await db.SaveChangesAsync();
        return slot;
    }
}