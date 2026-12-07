using UbbEvents.Domain.Offers;

namespace UbbEvents.Web.Formatting;

public static class LeaderText
{
    public static string? Email(string? email) => email is null || OfferLeader.IsAnonymizedEmail(email) ? null : email;

    public static string Describe(OfferLeaderData leader) => Email(leader.Email) is { } email
        ? $"{leader.FirstName} {leader.LastName} ({email})"
        : $"{leader.FirstName} {leader.LastName}";
}
