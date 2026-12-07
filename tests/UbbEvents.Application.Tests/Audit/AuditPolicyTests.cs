using System.Reflection;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Audit;

public sealed class AuditPolicyTests
{
    [Fact]
    public void EveryNamedFieldExistsOnItsEntity()
    {
        var missing = AuditPolicy.Rules
            .SelectMany(pair => (pair.Value.Hidden ?? []).Concat(pair.Value.Context ?? []).Concat(pair.Value.Ignored ?? [])
                .Where(name => pair.Key.GetProperty(name, BindingFlags.Public | BindingFlags.Instance) is null)
                .Select(name => $"{pair.Key.Name}.{name}"))
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void LeaderAndReservationHidePersonalData()
    {
        Assert.All(["FirstName", "LastName", "Email"], field => Assert.True(AuditPolicy.Rules[typeof(OfferLeader)].Hides(field)));
        Assert.All(
            ["InstitutionName", "InstitutionAddress", "GroupDescription"],
            field => Assert.True(AuditPolicy.Rules[typeof(Reservation)].Hides(field)));
        Assert.True(AuditPolicy.Rules[typeof(Reservation)].Ignores("RowVersion"));
    }
}
