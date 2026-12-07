using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.IO.Compression;
using System.Net;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class ReservationPanelPagesTests(AppFactory factory)
{
    private static readonly string[] Pages = ["/admin/reservations", "/admin/reservations/1", "/admin/reservations/sciezka/1"];

    private async Task<HttpResponseMessage> GetAsync(TestUser? user, string path) => await factory.ClientFor(user).GetAsync(path);

    [LocalDbFact]
    public async Task ReservationRolesOpenThePanel()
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

    [LocalDbFact]
    public async Task ReservationExportIsAWorkbookWithTermsAndPaths()
    {
        int mainEventId;
        await using (var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
        {
            mainEventId = (await TestData.EditionAsync(db)).MainEvent.Id;
        }

        var admin = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true);
        using var file = await GetAsync(admin, $"/admin/exports/rezerwacje?event={mainEventId}");
        using var both = await GetAsync(admin, $"/admin/exports/rezerwacje?event={mainEventId}&term=1");
        using var missing = await GetAsync(admin, $"/admin/exports/rezerwacje?term={int.MaxValue}");
        using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), $"/admin/exports/rezerwacje?event={mainEventId}");

        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.StartsWith("rezerwacje_piknik_", file.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        using var zip = new ZipArchive(await file.Content.ReadAsStreamAsync(), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.NotFound), (both.StatusCode, missing.StatusCode));
        Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
    }

    [LocalDbFact]
    public async Task PanelListsTheReservationSection()
    {
        using var coordinator = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Coordinator], TwoFactor: true), "/admin");
        var html = await coordinator.Content.ReadAsStringAsync();
        Assert.Contains("href=\"admin/reservations\"", html, StringComparison.Ordinal);
    }
}