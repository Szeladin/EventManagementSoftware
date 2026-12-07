using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Common;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static class DemoDataSeeder
{
    public const string EditionName = "Festiwal Nauki (dane pokazowe)";
    public const string GuestEmail = "konto.pokazowe@example.invalid";
    private const string SecondGuestEmail = "konto.pokazowe2@example.invalid";
    private const string ExclusivePathName = "Ścieżka młodego inżyniera";
    private const string LimitedPathName = "Ścieżka energii";

    private const string SystemUser = "demo-data";
    private const int GroupSize = 20;

    private static readonly Activity[] Activities =
    [
        new("Drukowanie 3D od projektu do modelu", "Warsztat", 0, 0, 9, 0, 90, "A016", 20, 3, "Anna", "Zielińska"),
        new("Roboty, które widzą", "Pokaz", 0, 0, 9, 30, 45, "A019", null, 0, "Marek", "Wrona"),
        new("Jak działa sztuczna inteligencja", "Wykład", 0, 0, 11, 0, 60, "A220", 80, 80, "Ewa", "Sikora"),
        new("Chemia w kuchni", "Laboratorium", 0, 0, 11, 0, 90, "L120", 15, 13, "Piotr", "Lis"),
        new("Programowanie mikrokontrolerów", "Warsztat", 0, 0, 13, 0, 120, "L128", 16, 4, "Olga", "Dudek"),
        new("Pokaz dronów", "Pokaz", 0, 0, 14, 0, 45, "A019", null, 0, "Tomasz", "Kruk"),
        new("Mosty z papieru", "Warsztat", 0, 1, 9, 0, 60, "A016", 24, 24, "Maria", "Bąk"),
        new("Energia ze słońca", "Wykład", 0, 1, 10, 15, 45, "A220", 60, 12, "Jan", "Sowa"),
        new("Mikroskop w akcji", "Laboratorium", 0, 1, 10, 30, 90, "L120", 12, 2, "Karolina", "Wilk"),
        new("Bezpieczeństwo w sieci", "Warsztat", 0, 1, 12, 30, 90, "B105", 20, 18, "Adam", "Czajka"),
        new("Fizyka zabawek", "Pokaz", 0, 1, 13, 0, 45, "A019", null, 0, "Zofia", "Mazur"),
        new("Materiały przyszłości", "Wykład", 0, 1, 14, 0, 60, "A220", 50, 5, "Paweł", "Kos", "Prowadzący jest nieobecny."),
        new("Nocne obserwacje nieba", "Pokaz", 1, 2, 18, 0, 60, "A019", null, 0, "Helena", "Gil"),
        new("Laboratorium kryminalistyki", "Laboratorium", 1, 2, 18, 30, 90, "L120", 14, 14, "Robert", "Jeż"),
        new("Elektronika po zmroku", "Warsztat", 1, 2, 19, 0, 90, "L128", 16, 9, "Natalia", "Sarna"),
        new("Kosmos w liczbach", "Wykład", 1, 2, 20, 30, 45, "A220", 70, 21, "Michał", "Dzik"),
    ];

    public static async Task SeedAsync(AppDbContext db, TimeProvider time, CancellationToken ct)
    {
        var author = await db.Accounts.OrderBy(a => a.CreatedAt).Select(a => a.Id).FirstOrDefaultAsync(ct);
        if (author is null || await db.Editions.AnyAsync(e => e.NamePl == EditionName, ct))
        {
            return;
        }

        var now = time.GetUtcNow();
        var first = time.Today().AddDays(14);
        var types = await db.ActivityTypes.ToDictionaryAsync(t => t.NamePl, ct);
        var fields = await db.ScienceFields.OrderBy(f => f.Id).Select(f => f.Id).ToListAsync(ct);
        var groups = await db.TargetGroups.OrderBy(g => g.Id).Select(g => g.Id).ToListAsync(ct);
        var rooms = await db.Locations.Where(l => l.BuildingId != null).ToDictionaryAsync(l => l.Name, l => l.Id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var guest = await GuestAsync(db, GuestEmail, "pokazowe", now, ct);
        var planned = new Dictionary<string, Slot>();
        var edition = Edition.Create(
            EditionName, "Science Festival (demo data)",
            "Zmyślony program do pokazania aplikacji.", "A made-up programme for presenting the application.",
            first, first.AddDays(2));
        MainEvent[] events =
        [
            edition.AddMainEvent("Piknik naukowy", "Science picnic", null, null, first, first.AddDays(1)),
            edition.AddMainEvent("Noc w laboratorium", "Night at the lab", null, null, first.AddDays(2), first.AddDays(2)),
        ];
        edition.SetTimeWindow(TimeWindowKind.Registration, time.Today().AddDays(-1), first.AddDays(-1));
        edition.Publish();
        db.Editions.Add(edition);
        await db.SaveChangesAsync(ct);

        for (var index = 0; index < Activities.Length; index++)
        {
            var activity = Activities[index];
            var type = types[activity.Type];
            var mainEvent = events[activity.Event];
            var content = new OfferContent(
                mainEvent.Id, type.Id, null, fields[index % fields.Count], groups[index % groups.Count], activity.Title,
                $"{activity.Title}: zmyślony opis zajęć do pokazania programu.", activity.Minutes, 1, activity.Capacity ?? 30, null, null);
            var email = $"prowadzacy{index + 1}@example.com";
            var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, activity.FirstName, activity.LastName, email)], [], now);
            offer.Submit(type, author, now);
            offer.Decide(OfferDecision.Accept, null, SystemUser, now);
            db.Offers.Add(offer);
            await db.SaveChangesAsync(ct);

            var term = new SlotTerm(
                first.AddDays(activity.Day), new TimeOnly(activity.Hour, activity.Minute), null, rooms[activity.Room], activity.Capacity,
                activity.Capacity is null ? ReservationKinds.None : ReservationKinds.All);
            var slot = Slot.Plan(offer, mainEvent, term);
            slot.RecountPlaces(activity.Reserved);
            db.Slots.Add(slot);
            await db.SaveChangesAsync(ct);
            planned[activity.Title] = slot;

            db.Reservations.AddRange(GroupReservations(guest, slot, activity.Reserved, now));
            if (activity.CancelMessage is not null)
            {
                slot.Cancel(activity.CancelMessage);
            }

            offer.FinishPlanning(1, SystemUser, now);
            await db.SaveChangesAsync(ct);
        }

        await PathsAsync(db, events, planned, guest, now, ct);
        await WaitlistAsync(db, edition, planned["Mosty z papieru"], guest, time, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task PathsAsync(
        AppDbContext db, MainEvent[] events, Dictionary<string, Slot> planned, string guest, DateTimeOffset now, CancellationToken ct)
    {
        var picnic = events[0];
        var printing = planned["Drukowanie 3D od projektu do modelu"];
        var engineer = EducationPath.Create(
            picnic,
            new PathDetails(
                ExclusivePathName, "Young engineer path", "Druk 3D i mikrokontrolery dla jednej klasy.",
                "3D printing and microcontrollers for one class.", printing.Date, "Hol główny, budynek A", new TimeOnly(8, 40),
                PathMode.Exclusive, null, ReservationKinds.Group),
            [PathTerm.From(printing, picnic.Id), PathTerm.From(planned["Programowanie mikrokontrolerów"], picnic.Id)]);
        engineer.AddPoint(new PathPointInput(new TimeOnly(8, 40), new TimeOnly(8, 55), "Zbiórka i powitanie", "Meeting and welcome", "Hol główny, budynek A"));
        engineer.AddPoint(new PathPointInput(new TimeOnly(11, 0), new TimeOnly(12, 0), "Przerwa obiadowa", "Lunch break", "Stołówka"));
        engineer.Publish();

        var sun = planned["Energia ze słońca"];
        PathTerm[] energyTerms = [PathTerm.From(sun, picnic.Id), PathTerm.From(planned["Fizyka zabawek"], picnic.Id)];
        var energy = EducationPath.Create(
            picnic,
            new PathDetails(
                LimitedPathName, "Energy path", "Wykład o energii słonecznej i pokaz fizyki zabawek.",
                "A talk on solar energy and a toy physics show.", sun.Date, "Wejście główne", null, PathMode.Limited, 30,
                ReservationKinds.All),
            energyTerms);
        energy.Publish();
        db.Paths.AddRange(engineer, energy);
        await db.SaveChangesAsync(ct);

        var booking = Reservation.Create(
            guest, energy, new ReservationDetails(ReservationKind.Group, 9, 1, "Szkoła pokazowa nr 7"), now);
        db.Reservations.Add(booking);
        foreach (var term in energyTerms.Where(t => t.CountsPlaces))
        {
            var slot = planned.Values.Single(s => s.Id == term.SlotId);
            slot.RecountPlaces(slot.ReservedPlaces + booking.Places);
        }

        await db.SaveChangesAsync(ct);
        await db.Paths.Where(p => p.Id == energy.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ReservedPlaces, booking.Places), ct);
    }

    private static async Task WaitlistAsync(AppDbContext db, Edition edition, Slot full, string guest, TimeProvider time, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var second = await GuestAsync(db, SecondGuestEmail, "pokazowe 2", now, ct);
        var accounts = await db.Accounts.Where(a => a.Id == guest || a.Id == second).ToDictionaryAsync(a => a.Id, ct);
        db.WaitlistEntries.AddRange(
            WaitlistEntry.Join(
                accounts[guest], full, edition, new ReservationDetails(ReservationKind.Group, 18, 2, "Szkoła pokazowa nr 8"), time.LocalNow(), now),
            WaitlistEntry.Join(
                accounts[second], full, edition, new ReservationDetails(ReservationKind.Private, 3), time.LocalNow(), now.AddMinutes(1)));
        await db.SaveChangesAsync(ct);
    }

    private static async Task<string> GuestAsync(AppDbContext db, string email, string lastName, DateTimeOffset now, CancellationToken ct)
    {
        var normalized = email.ToUpperInvariant();
        if (await db.Users.Where(u => u.NormalizedEmail == normalized).Select(u => u.Id).FirstOrDefaultAsync(ct) is { } existing)
        {
            return existing;
        }

        var id = Guid.NewGuid().ToString();
        db.Users.Add(new ApplicationUser
        {
            Id = id,
            UserName = email,
            NormalizedUserName = normalized,
            Email = email,
            NormalizedEmail = normalized,
            EmailConfirmed = true,
            SecurityStamp = Guid.NewGuid().ToString("N"),
        });
        db.Accounts.Add(Account.Register(id, "Konto", lastName, Language.Pl, now));
        await db.SaveChangesAsync(ct);
        return id;
    }

    private static IEnumerable<Reservation> GroupReservations(string userId, Slot slot, int places, DateTimeOffset now)
    {
        for (var number = 1; places > 0; number++)
        {
            var participants = Math.Min(places, GroupSize);
            places -= participants;
            yield return Reservation.Create(
                userId, slot, new ReservationDetails(ReservationKind.Group, participants, 0, $"Szkoła pokazowa nr {number}"), now);
        }
    }

    private sealed record Activity(
        string Title, string Type, int Event, int Day, int Hour, int Minute, int Minutes, string Room, int? Capacity, int Reserved,
        string FirstName, string LastName, string? CancelMessage = null);
}