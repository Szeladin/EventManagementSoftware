using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Tests.Accounts;
using UbbEvents.Application.Tests.Offers;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class ReminderTests
{
    private const string Owner = "u1";
    private const int SlotId = 50;
    private const int EventId = 4;
    private static readonly DateOnly Day = new(2030, 5, 20);
    private static readonly DateTimeOffset Booked = new(2030, 5, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 19, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeDatabase database = new();
    private readonly FakeIdentity identity = new();
    private readonly Composer composer = new();
    private readonly MainEvent mainEvent;
    private readonly Slot slot;

    private sealed class Composer : IEmailComposer
    {
        public List<EmailRequest> Requests { get; } = [];

        public Task<EmailMessage> ComposeAsync(EmailRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(new EmailMessage(request.Recipient.Email, null, request.Kind, "", ""));
        }
    }

    public ReminderTests()
    {
        var edition = Edition.Create("Festiwal Nauki", null, null, null, Day, Day.AddDays(2)).WithId(1);
        mainEvent = edition.AddMainEvent("Piknik", null, null, null, Day, Day.AddDays(2)).WithId(EventId);
        var type = (ActivityType)DictionaryEntry.Create(DictionaryKind.ActivityType, "Warsztat", null, 1).WithId(3);
        var content = new OfferContent(EventId, 3, null, 8, 9, "Druk 3D", "Opis.", 90, 1, 10, null, null);
        var offer = Offer.Create("author", content, type, [new OfferLeaderData(null, "Anna", "Nowak", "anna@example.com")], [], Booked);
        offer.Submit(type, "author", Booked);
        offer.Decide(OfferDecision.Accept, null, "d-1", Booked);
        slot = Slot.Plan(offer, mainEvent, new SlotTerm(Day, new TimeOnly(10, 0), null, 7, 10)).WithId(SlotId);
        database.Reservations.Slots[SlotId] = new SlotToReserve(slot, EventId, "Druk 3D", "A, sala 016");
        identity.Add(Owner);
    }

    private Reservation Booking(int id, DateTimeOffset? at = null, int daysBefore = 1, DateOnly? date = null)
    {
        var reservation = Reservation.Create(Owner, slot, new ReservationDetails(ReservationKind.Private, 2), at ?? Booked).WithId(id);
        database.Reservations.Added.Add(reservation);
        database.Reservations.ReminderCandidates.Add(new ReminderCandidate(id, date ?? Day, daysBefore, at ?? Booked));
        return reservation;
    }

    private Task<int> SendAsync(int limit = 50) =>
        new SendReminders(database, new ReservationEmails(identity, composer, new FakeReservationLinks()), time, Access.System).ExecuteAsync(limit);

    [Fact]
    public async Task DueBookingGetsOneReminderWithTheTerm()
    {
        var reservation = Booking(7);

        Assert.Equal(1, await SendAsync());
        Assert.Equal(0, await SendAsync());

        Assert.Equal(time.GetUtcNow(), reservation.ReminderSentAt);
        var request = Assert.Single(composer.Requests);
        Assert.Equal((EmailKinds.ReservationReminder, "Druk 3D", Day, 2), (request.Kind, request.Reservation!.Title, request.Reservation.Date, request.Reservation.Places));
        Assert.Single(database.Emails.Queued);
    }

    [Fact]
    public async Task BookingMadeOnTheReminderDayGetsNone()
    {
        var reservation = Booking(7, at: new DateTimeOffset(2030, 5, 19, 7, 0, 0, TimeSpan.Zero));

        Assert.Equal(0, await SendAsync());
        Assert.Null(reservation.ReminderSentAt);
    }

    [Fact]
    public async Task NothingIsSentOnTheActivityDayOrWhenTurnedOff()
    {
        Booking(7, date: new DateOnly(2030, 5, 19));
        Booking(8, daysBefore: 0);

        Assert.Equal(0, await SendAsync());
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task CancelledBookingOrTermGetsNone()
    {
        Booking(7).Cancel(byOrganizer: false, null, Booked);
        Assert.Equal(0, await SendAsync());

        Booking(8);
        slot.Cancel("Prowadzący zachorował.");
        Assert.Equal(0, await SendAsync());
        Assert.Empty(composer.Requests);
    }

    [Fact]
    public async Task BatchIsLimited()
    {
        Booking(7);
        Booking(8);

        Assert.Equal(1, await SendAsync(limit: 1));
        Assert.Equal(1, await SendAsync(limit: 1));
        Assert.Equal(0, await SendAsync(limit: 1));
    }

    [Fact]
    public async Task PathBookingGetsReminderWithThePathName()
    {
        PathTerm[] terms = [PathTerm.From(slot, EventId)];
        var details = new PathDetails("Ścieżka druku", null, null, null, Day, "Hol", null, PathMode.Limited, 10, ReservationKinds.All);
        var path = EducationPath.Create(mainEvent, details, terms).WithId(30);
        path.Publish();
        database.Reservations.Paths[30] = new PathToReserve(path, terms);
        var reservation = Reservation.Create(Owner, path, new ReservationDetails(ReservationKind.Private, 3), Booked).WithId(9);
        database.Reservations.Added.Add(reservation);
        database.Reservations.ReminderCandidates.Add(new ReminderCandidate(9, Day, 1, Booked));

        Assert.Equal(1, await SendAsync());
        Assert.Equal(("Ścieżka druku", "Hol", 3), (composer.Requests[0].Reservation!.Title, composer.Requests[0].Reservation!.Place, composer.Requests[0].Reservation!.Places));

        path.Cancel("Odwołana.");
        reservation.ResetReminder();
        Assert.Equal(0, await SendAsync());
    }
}