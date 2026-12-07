using System.IO.Compression;
using System.Net;
using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class SchedulePagesTests(AppFactory factory)
{
    private static readonly string[] Pages =
    [
        "/admin/schedule", "/admin/schedule/offers/1", "/admin/schedule/grid",
        "/admin/schedule/paths", "/admin/schedule/paths/new?event=1", "/admin/schedule/paths/1",
    ];

    private async Task<HttpResponseMessage> GetAsync(TestUser? user, string path) => await factory.ClientFor(user).GetAsync(path);

    [LocalDbFact]
    public async Task PlanningRolesOpenTheSchedule()
    {
        foreach (var role in new[] { BuiltInRoles.Coordinator, BuiltInRoles.ChiefCoordinator, BuiltInRoles.Admin })
        {
            foreach (var path in Pages)
            {
                using var response = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [role], TwoFactor: true), path);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }
    }

    [LocalDbFact]
    public async Task ScheduleExportIsAWorkbookForPlanners()
    {
        using var planner = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true), "/admin/exports/harmonogram");
        using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), "/admin/exports/harmonogram");

        Assert.Equal(HttpStatusCode.OK, planner.StatusCode);
        Assert.StartsWith("harmonogram_wszystkie_", planner.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        using var zip = new ZipArchive(await planner.Content.ReadAsStreamAsync(), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
        Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
    }

    [LocalDbFact]
    public async Task OtherAccountsAreKeptOut()
    {
        foreach (var path in Pages)
        {
            using var guest = await GetAsync(null, path);
            using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), path);
            using var withoutTwoFactor = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Coordinator]), path);

            Assert.Equal("/Account/Login", guest.Headers.Location?.AbsolutePath);
            Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
            Assert.Equal("/Account/AccessDenied", withoutTwoFactor.Headers.Location?.AbsolutePath);
        }
    }
}