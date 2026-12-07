using UbbEvents.Domain.Common;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;

namespace UbbEvents.Domain.Tests.Privacy;

public class PrivacyTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 5, 1);

    private static PrivacyClauseVersion Clause(int no, DateOnly validFrom, DateOnly? createdOn = null) =>
        PrivacyClauseVersion.Create(no, $"Treść {no}", null, validFrom, createdOn ?? validFrom, User, Now);

    [Fact]
    public void NewClauseCanStartTodayOrLater()
    {
        var clause = PrivacyClauseVersion.Create(1, "  Treść  ", " ", Today, Today, User, Now);

        Assert.Equal("Treść", clause.ContentPl);
        Assert.Null(clause.ContentEn);
        Assert.True(clause.IsInForce(Today));
        Assert.False(Clause(2, Today.AddDays(1), Today).IsInForce(Today));
    }

    [Fact]
    public void ClauseCannotStartInThePast()
    {
        var ex = Assert.Throws<DomainException>(
            () => PrivacyClauseVersion.Create(1, "Treść", null, Today.AddDays(-1), Today, User, Now));

        Assert.Equal(DomainErrors.ClauseDateInPast, ex.Code);
    }

    [Fact]
    public void ClauseNeedsPolishContent()
    {
        var ex = Assert.Throws<DomainException>(() => PrivacyClauseVersion.Create(1, " ", "Content", Today, Today, User, Now));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Theory]
    [InlineData("Treść", null, false)]
    [InlineData("Kontakt: [do uzupełnienia]", null, true)]
    [InlineData("Treść", "Contact: [to be completed]", true)]
    [InlineData("Treść", "Content", false)]
    public void SquareBracketsMarkPlacesToComplete(string polish, string? english, bool expected) =>
        Assert.Equal(expected, PrivacyClauseVersion.Create(1, polish, english, Today, Today, User, Now).HasPlaceholders);

    [Fact]
    public void CurrentClauseIsLatestThatAlreadyStarted()
    {
        var versions = new[]
        {
            Clause(1, Today.AddDays(-30)), Clause(2, Today.AddDays(-5)), Clause(3, Today.AddDays(-5)),
            Clause(4, Today.AddDays(2), Today),
        };

        Assert.Equal(3, PrivacyClauseVersion.Current(versions, Today)!.VersionNo);
        Assert.Equal(4, PrivacyClauseVersion.Current(versions, Today.AddDays(2))!.VersionNo);
        Assert.Null(PrivacyClauseVersion.Current(versions, Today.AddDays(-31)));
    }

    [Fact]
    public void ConsentRemembersContext()
    {
        var registration = Consent.ForRegistration(User, 3, Now);
        var reservation = Consent.ForReservation(User, 3, 15, Now);

        Assert.Equal(ConsentContext.Registration, registration.Context);
        Assert.Null(registration.ReservationId);
        Assert.Equal(ConsentContext.Reservation, reservation.Context);
        Assert.Equal(15, reservation.ReservationId);
        Assert.Equal(Now, reservation.GivenAt);
    }

    [Fact]
    public void AnonymizedLeadersInProposalLoseNameAndEmail()
    {
        var proposed = new OfferChange(
            "Drukowanie 3D", 60, 2, 20, null, null,
            [new OfferLeaderData(1, "Jan", "Kowalski", "jan@example.com"), new OfferLeaderData(null, "Ewa", "Nowak", "ewa@example.com")],
            []);
        var request = OfferChangeRequest.Create(5, User, proposed, Now);

        var changed = request.AnonymizeLeaders(email => email == "ewa@example.com");

        var leaders = request.Proposed.Leaders;
        Assert.True(changed);
        Assert.Equal("Jan", leaders[0].FirstName);
        Assert.Equal(OfferLeader.AnonymizedFirstName, leaders[1].FirstName);
        Assert.Equal(OfferLeader.AnonymizedLastName, leaders[1].LastName);
        Assert.True(OfferLeader.IsAnonymizedEmail(leaders[1].Email));
        Assert.DoesNotContain(leaders, l => l.Email == "ewa@example.com");
        Assert.Equal("Drukowanie 3D", request.Proposed.Title);
    }

    [Fact]
    public void ProposalWithoutMatchingLeaderStaysUntouched()
    {
        var proposed = new OfferChange("Tytuł", 60, 1, 20, null, null, [new OfferLeaderData(1, "Jan", "Kowalski", "jan@example.com")], []);
        var request = OfferChangeRequest.Create(5, User, proposed, Now);
        var before = request.Proposed;

        Assert.False(request.AnonymizeLeaders(email => email == "inna@example.com"));
        Assert.Same(before, request.Proposed);

        Assert.True(request.AnonymizeLeaders(_ => true));
        Assert.False(request.AnonymizeLeaders(_ => true));
    }
}