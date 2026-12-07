using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web.Components.Pages.Reservations;
using UbbEvents.Web.Security;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ReservationFormTests
{
    private static List<string> Invalid(ReservationFormModel model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return [.. results.SelectMany(r => r.MemberNames)];
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void PrivateBookingIsForOneToTenPeople(int participants, bool valid)
    {
        var model = new ReservationFormModel { Kind = ReservationKind.Private, Participants = participants, ClauseAccepted = true };

        Assert.Equal(valid, !Invalid(model).Contains(nameof(ReservationFormModel.Participants)));
    }

    [Fact]
    public void GroupNeedsInstitutionAndCountsGuardians()
    {
        var model = new ReservationFormModel { Kind = ReservationKind.Group, Participants = 20, Guardians = 2, ClauseAccepted = true };

        Assert.Equal([nameof(ReservationFormModel.InstitutionName)], Invalid(model));
        model.InstitutionName = "SP 5";
        Assert.Empty(Invalid(model));
        Assert.Equal(22, model.Places);
        Assert.Equal((ReservationKind.Group, 20, 2, "SP 5"), (model.ToDetails().Kind, model.ToDetails().Participants, model.ToDetails().Guardians, model.ToDetails().InstitutionName));
    }

    [Fact]
    public void PrivateBookingDropsGroupData()
    {
        var model = new ReservationFormModel { Kind = ReservationKind.Private, Participants = 3, Guardians = 4, InstitutionName = "SP 5", ClauseAccepted = true };

        Assert.Equal(3, model.Places);
        Assert.Equal(new ReservationDetails(ReservationKind.Private, 3), model.ToDetails());
    }

    [Fact]
    public void ChangeFormStartsFromTheReservation()
    {
        var row = new MyReservationRow(
            7, 50, 3, "Druk 3D", new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 30), "A, sala 016", ReservationKind.Group,
            20, 2, "SP 5", "ul. Szkolna 1", "klasa 6b", true, ReservationStatus.Confirmed, null, false, 1);

        var model = ReservationFormModel.From(row);

        Assert.Empty(Invalid(model));
        Assert.Equal(
            new ReservationDetails(ReservationKind.Group, 20, 2, "SP 5", "ul. Szkolna 1", "klasa 6b", NeedsBusParking: true),
            model.ToDetails());
    }

    [Fact]
    public void ClauseMustBeAccepted()
    {
        var model = new ReservationFormModel { Kind = ReservationKind.Private, Participants = 2 };

        Assert.Contains(nameof(ReservationFormModel.ClauseAccepted), Invalid(model));
    }

    [Fact]
    public void AttemptsAreLimitedPerAccount()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RateLimiting:ReservationsPerUserPerMinute"] = "3" })
            .Build();
        using var attempts = new ReservationAttempts(config);

        Assert.Equal([true, true, true, false], Enumerable.Range(0, 4).Select(_ => attempts.TryAttempt("u1")));
        Assert.True(attempts.TryAttempt("u2"));
    }
}