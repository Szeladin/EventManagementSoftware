using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Seeding;
using UbbEvents.Web.Hosting;

namespace UbbEvents.IntegrationTests.Database;

[Collection(DatabaseCollection.Name)]
public sealed class DemoDataTests(DatabaseFixture fixture)
{
    private const string DemoEdition = "Festiwal Nauki (dane pokazowe)";
    private const string DemoGuest = "konto.pokazowe@example.invalid";
    private const string SecondDemoGuest = "konto.pokazowe2@example.invalid";
    private const string ExclusivePath = "Ścieżka młodego inżyniera";
    private const string LimitedPath = "Ścieżka energii";

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private static IConfiguration Config(string? enabled) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["DemoData:Enabled"] = enabled })
        .Build();

    [Theory]
    [InlineData("Development", "true", true)]
    [InlineData("Development", "false", false)]
    [InlineData("Development", null, false)]
    [InlineData("Production", "true", false)]
    [InlineData("Staging", "true", false)]
    public void DemoDataNeedDevelopmentAndTheSetting(string environment, string? enabled, bool expected) =>
        Assert.Equal(expected, DemoDataSwitch.IsOn(new HostingEnvironment { EnvironmentName = environment }, Config(enabled)));

    [LocalDbFact]
    public async Task DemoProgramIsPublicShowsEveryStateAndIsAddedOnce()
    {
        await StartupData.SeedDemoAsync(fixture.Services);
        await StartupData.SeedDemoAsync(fixture.Services);

        await using var db = await DbAsync();
        var id = await db.Editions.Where(e => e.NamePl == DemoEdition).Select(e => e.Id).SingleAsync();
        var today = TestClock.Today;
        var source = await fixture.Services.GetRequiredService<IProgramQueries>().GetAsync(id, today);

        Assert.NotNull(source);
        Assert.Equal(16, source.Terms.Count);
        Assert.Equal(2, source.MainEvents.Count);
        Assert.Contains(source.Terms, t => t.IsCancelled);
        Assert.Contains(source.Terms, t => t.IsOpenAccess);
        Assert.Contains(source.Terms, t => t.AcceptsReservations && t.FreePlaces == 0);
        Assert.Contains(source.Terms, t => t.HasFreePlaces && t.FreePlaces * 4 < t.Capacity);
    }

    [LocalDbFact]
    public async Task DemoLeadersUseOnlyReservedExampleAddresses()
    {
        await StartupData.SeedDemoAsync(fixture.Services);

        await using var db = await DbAsync();
        var id = await db.Editions.Where(e => e.NamePl == DemoEdition).Select(e => e.Id).SingleAsync();
        var events = await db.Editions.Where(e => e.Id == id).SelectMany(e => e.MainEvents).Select(m => m.Id).ToListAsync();
        var emails = await db.Offers.Where(o => events.Contains(o.MainEventId)).SelectMany(o => o.Leaders).Select(l => l.Email).ToListAsync();

        Assert.Equal(16, emails.Count);
        Assert.All(emails, email => Assert.EndsWith("@example.com", email, StringComparison.Ordinal));
    }

    [LocalDbFact]
    public async Task DemoTermsDoNotCollideInOneRoom()
    {
        await StartupData.SeedDemoAsync(fixture.Services);

        await using var db = await DbAsync();
        var id = await db.Editions.Where(e => e.NamePl == DemoEdition).Select(e => e.Id).SingleAsync();
        var today = TestClock.Today;
        var terms = (await fixture.Services.GetRequiredService<IProgramQueries>().GetAsync(id, today))!.Terms;

        var collisions = terms.Where(a => terms.Any(b => a.SlotId < b.SlotId && a.Date == b.Date && a.LocationName == b.LocationName
            && a.StartTime < b.EndTime && b.StartTime < a.EndTime));

        Assert.Empty(collisions);
    }

    [LocalDbFact]
    public async Task DemoPlacesComeFromReservationsOfTheDemoAccount()
    {
        await StartupData.SeedDemoAsync(fixture.Services);

        await using var db = await DbAsync();
        var guest = await db.Users.SingleAsync(u => u.Email == DemoGuest);
        var id = await db.Editions.Where(e => e.NamePl == DemoEdition).Select(e => e.Id).SingleAsync();
        var events = await db.Editions.Where(e => e.Id == id).SelectMany(e => e.MainEvents).Select(m => m.Id).ToListAsync();
        var offers = await db.Offers.Where(o => events.Contains(o.MainEventId)).Select(o => o.Id).ToListAsync();
        var slots = await db.Slots.Where(s => offers.Contains(s.OfferId)).ToListAsync();
        var ids = slots.Select(s => s.Id).ToList();
        var reservations = await db.Reservations.Where(r => r.SlotId != null && ids.Contains(r.SlotId.Value)).ToListAsync();
        var pathPlaces = await (
            from link in db.Set<PathSlot>()
            join reservation in db.Reservations on (int?)link.PathId equals reservation.PathId
            where ids.Contains(link.SlotId) && reservation.Status == ReservationStatus.Confirmed
            select new { link.SlotId, Places = reservation.ParticipantsCount + reservation.GuardiansCount })
            .ToListAsync();

        Assert.Null(guest.PasswordHash);
        Assert.Contains(slots, s => s.ReservedPlaces > 20);
        Assert.All(reservations, r => Assert.Equal((guest.Id, ReservationKind.Group, ReservationStatus.Confirmed), (r.UserId, r.Kind, r.Status)));
        Assert.All(slots.Where(s => s.Status != SlotStatus.Cancelled), s =>
            Assert.Equal(s.ReservedPlaces,
                reservations.Where(r => r.SlotId == s.Id).Sum(r => r.Places) + pathPlaces.Where(p => p.SlotId == s.Id).Sum(p => p.Places)));
    }

    [LocalDbFact]
    public async Task DemoHasBothPathKindsAndAWaitingQueue()
    {
        await StartupData.SeedDemoAsync(fixture.Services);

        await using var db = await DbAsync();
        var paths = await db.Paths.Include(p => p.Points).Include(p => p.Slots)
            .Where(p => p.NamePl == ExclusivePath || p.NamePl == LimitedPath)
            .ToDictionaryAsync(p => p.NamePl);
        var exclusive = paths[ExclusivePath];
        var limited = paths[LimitedPath];
        var booked = await db.Reservations.Where(r => r.PathId == limited.Id).ToListAsync();
        var waiting = await (
            from entry in db.WaitlistEntries
            join slot in db.Slots on entry.SlotId equals slot.Id
            join user in db.Users on entry.UserId equals user.Id
            where entry.Status == WaitlistStatus.Waiting && (user.Email == DemoGuest || user.Email == SecondDemoGuest)
            select new { slot.Id, slot.Capacity, slot.ReservedPlaces, user.Email })
            .ToListAsync();

        Assert.Equal((PathMode.Exclusive, true, 0, 2, 2), (exclusive.Mode, exclusive.IsPublished, exclusive.ReservedPlaces, exclusive.Points.Count, exclusive.Slots.Count));
        Assert.Equal((PathMode.Limited, true, 10), (limited.Mode, limited.IsPublished, limited.ReservedPlaces));
        Assert.Equal(limited.ReservedPlaces, booked.Sum(r => r.Places));
        Assert.Equal(2, waiting.Select(w => w.Email).Distinct().Count());
        Assert.All(waiting, w => Assert.Equal(w.Capacity, w.ReservedPlaces));
        Assert.All(waiting, w => Assert.EndsWith("@example.invalid", w.Email, StringComparison.Ordinal));
    }
}