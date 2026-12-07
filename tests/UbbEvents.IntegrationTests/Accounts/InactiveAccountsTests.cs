using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Accounts;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Accounts;

[Collection(DatabaseCollection.Name)]
public sealed class InactiveAccountsTests(DatabaseFixture fixture)
{
    private static readonly DateTimeOffset LongAgo = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = TestData.FirstDay.AddDays(-10);

    private IInactiveAccounts Candidates => fixture.Services.GetRequiredService<IInactiveAccounts>();

    private Task<AppDbContext> DbAsync() => fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();

    private async Task<ApplicationUser> IdleAsync(string name, DateTimeOffset? warnedAt = null, params string[] roles)
    {
        var user = await TestUsers.CreateAsync(fixture.Services, name, "Nieaktywna", confirmed: true, roles: roles);
        await using var db = await DbAsync();
        var account = await db.Accounts.SingleAsync(a => a.Id == user.Id);
        account.RecordSignIn(LongAgo);
        if (warnedAt is { } at)
        {
            account.WarnInactivity(at);
        }

        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<Offer> OfferLedByAsync(AppDbContext db, MainEvent mainEvent, string email)
    {
        var author = await TestData.AdminIdAsync(db);
        var type = await db.ActivityTypes.SingleAsync(t => t.NamePl == "Warsztat");
        var content = new OfferContent(
            mainEvent.Id, type.Id, null, (await db.ScienceFields.OrderBy(x => x.Id).FirstAsync()).Id, (await db.TargetGroups.OrderBy(x => x.Id).FirstAsync()).Id,
            "Oferta prowadzącej", "Opis.", 60, 1, 20, null, null);
        var offer = Offer.Create(author, content, type, [new OfferLeaderData(null, "Ola", "Prowadząca", email)], [], TestData.Now);
        offer.Submit(type, author, TestData.Now);
        db.Offers.Add(offer);
        await db.SaveChangesAsync();
        return offer;
    }

    [LocalDbFact]
    public async Task OnlyPlainUsersWithoutOngoingEditionAreWarned()
    {
        var idle = await IdleAsync("Ola", roles: BuiltInRoles.User);
        var coordinator = await IdleAsync("Koordynatorka", roles: BuiltInRoles.Coordinator);
        var booked = await IdleAsync("Rezerwująca");
        var leader = await IdleAsync("Prowadząca");
        var waiting = await IdleAsync("Czekająca");
        var warned = await IdleAsync("Ostrzeżona", LongAgo.AddDays(1));
        var recent = await TestUsers.CreateAsync(fixture.Services, "Świeża", "Aktywna", confirmed: true);
        await using (var db = await DbAsync())
        {
            var (_, mainEvent) = await TestData.EditionAsync(db);
            var offer = await TestData.AcceptedOfferAsync(db, mainEvent);
            var slot = await TestData.SlotAsync(db, offer, mainEvent, capacity: 20);
            var two = new ReservationDetails(ReservationKind.Private, 2);
            db.Reservations.Add(Reservation.Create(booked.Id, slot, two, TestData.Now));
            db.WaitlistEntries.Add(WaitlistEntry.Create(waiting.Id, slot, two, TestData.Now));
            await OfferLedByAsync(db, mainEvent, leader.Email!);
        }

        var toWarn = await Candidates.ToWarnAsync(LongAgo.AddMonths(1), Today, 1000);
        var afterEdition = await Candidates.ToWarnAsync(LongAgo.AddMonths(1), TestData.LastDay.AddDays(1), 1000);

        Assert.Contains(idle.Id, toWarn);
        Assert.DoesNotContain(coordinator.Id, toWarn);
        Assert.DoesNotContain(booked.Id, toWarn);
        Assert.DoesNotContain(leader.Id, toWarn);
        Assert.DoesNotContain(waiting.Id, toWarn);
        Assert.DoesNotContain(warned.Id, toWarn);
        Assert.DoesNotContain(recent.Id, toWarn);
        Assert.Contains(booked.Id, afterEdition);
        Assert.Contains(leader.Id, afterEdition);
    }

    [LocalDbFact]
    public async Task WarnedAccountIsDeletedOnlyAfterTheGracePeriod()
    {
        var due = await IdleAsync("Do usunięcia", LongAgo);
        var fresh = await IdleAsync("Świeżo ostrzeżona", LongAgo.AddDays(20));
        var notWarned = await IdleAsync("Bez ostrzeżenia");

        var toDelete = await Candidates.ToDeleteAsync(LongAgo.AddDays(10), Today, 1000);

        Assert.Contains(due.Id, toDelete);
        Assert.DoesNotContain(fresh.Id, toDelete);
        Assert.DoesNotContain(notWarned.Id, toDelete);
        Assert.True(await Candidates.MayDeleteAsync(due.Id, LongAgo.AddDays(10), Today));
        Assert.False(await Candidates.MayDeleteAsync(fresh.Id, LongAgo.AddDays(10), Today));
        Assert.False(await Candidates.MayDeleteAsync(notWarned.Id, LongAgo.AddDays(10), Today));

        await using (var db = await DbAsync())
        {
            (await db.Accounts.SingleAsync(a => a.Id == due.Id)).RecordSignIn(LongAgo.AddDays(11));
            await db.SaveChangesAsync();
        }

        Assert.False(await Candidates.MayDeleteAsync(due.Id, LongAgo.AddDays(10), Today));
    }

    [LocalDbFact]
    public async Task DeletingAccountAnonymizesItsLeaderEntriesAndProposals()
    {
        var user = await TestUsers.CreateAsync(fixture.Services, "Ewa", "Prowadząca", confirmed: true);
        int offerId, proposalId, otherLeaderOfferId;
        await using (var db = await DbAsync())
        {
            var (_, mainEvent) = await TestData.EditionAsync(db);
            var offer = await OfferLedByAsync(db, mainEvent, user.Email!);
            var other = await TestData.AcceptedOfferAsync(db, mainEvent);
            var proposal = OfferChangeRequest.Create(
                other.Id, other.AuthorId!,
                new OfferChange("Drukowanie 3D", 90, 2, 20, null, null, [new OfferLeaderData(null, "Ewa", "Prowadząca", user.Email!.ToUpperInvariant())], []),
                TestData.Now);
            db.OfferChangeRequests.Add(proposal);
            await db.SaveChangesAsync();
            (offerId, proposalId, otherLeaderOfferId) = (offer.Id, proposal.Id, other.Id);
        }

        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IAccountIdentity>().DeleteAsync(user.Id);
        }

        await using var check = await DbAsync();
        Assert.True(OfferLeader.IsAnonymizedEmail((await check.Set<OfferLeader>().SingleAsync(l => l.OfferId == offerId)).Email));
        Assert.False(OfferLeader.IsAnonymizedEmail((await check.Set<OfferLeader>().SingleAsync(l => l.OfferId == otherLeaderOfferId)).Email));
        Assert.True(OfferLeader.IsAnonymizedEmail((await check.OfferChangeRequests.SingleAsync(c => c.Id == proposalId)).Proposed.Leaders[0].Email));
        var entry = await check.AuditEntries.SingleAsync(e => e.Action == AuditAction.Anonymize && e.EntityId == user.Id);
        Assert.Contains(entry.Changes!, c => c.Field == "Leaders" && c.After == "1");
        Assert.Contains(entry.Changes!, c => c.Field == "Proposals" && c.After == "1");
        Assert.False(await check.Accounts.AnyAsync(a => a.Id == user.Id));
    }
}