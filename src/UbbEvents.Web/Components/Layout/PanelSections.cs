using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using UbbEvents.Web.Security;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Web.Components.Layout;

public sealed record PanelSection(string Href, string Key, string Policy);

public sealed record PanelGroup(string Key, IReadOnlyList<PanelSection> Sections);

public static class PanelSections
{
    public static readonly IReadOnlyList<PanelGroup> Groups =
    [
        new("Events",
        [
            new("admin/editions", "Editions", Permissions.ManageEditions),
            new("admin/offers", "Offers", Policies.ReviewOffers),
            new("admin/schedule", "Schedule", Permissions.PlanSchedule),
            new("admin/reservations", "Reservations", Permissions.ManageReservations),
        ]),
        new("Resources",
        [
            new("admin/dictionaries", "Dictionaries", Permissions.ManageDictionaries),
            new("admin/locations", "Locations", Permissions.ManageLocations),
            new("admin/emails", "Emails", Permissions.ManageEmails),
        ]),
        new("People",
        [
            new("admin/users", "Accounts", Policies.Admin),
            new("admin/roles", "Roles", Policies.Admin),
        ]),
        new("System",
        [
            new("admin/audit", "Audit", Policies.Admin),
            new("admin/clauses", "Clauses", Policies.Admin),
            new("admin/settings", "Settings", Policies.Admin),
        ]),
    ];

    public static async Task<IReadOnlyList<PanelGroup>> VisibleAsync(IAuthorizationService authorization, ClaimsPrincipal user)
    {
        var visible = new List<PanelGroup>();
        foreach (var group in Groups)
        {
            var sections = new List<PanelSection>();
            foreach (var section in group.Sections)
            {
                if ((await authorization.AuthorizeAsync(user, section.Policy)).Succeeded)
                {
                    sections.Add(section);
                }
            }

            if (sections.Count > 0)
            {
                visible.Add(new PanelGroup(group.Key, sections));
            }
        }

        return visible;
    }
}
