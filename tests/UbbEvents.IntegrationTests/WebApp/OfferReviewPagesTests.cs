using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.IO.Compression;
using System.Net;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class OfferReviewPagesTests(AppFactory factory)
{
    private static readonly string[] Pages = ["/admin/offers", "/admin/offers/1"];

    private async Task<HttpResponseMessage> GetAsync(TestUser? user, string path) => await factory.ClientFor(user).GetAsync(path);

    [LocalDbFact]
    public async Task CoordinatorRolesOpenTheOfferPanel()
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
        using var guest = await GetAsync(null, "/admin/offers");
        using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), "/admin/offers");
        using var withoutTwoFactor = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Coordinator]), "/admin/offers");

        Assert.Equal("/Account/Login", guest.Headers.Location?.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", withoutTwoFactor.Headers.Location?.AbsolutePath);
    }

    [LocalDbFact]
    public async Task OfferExportIsAWorkbookOnlyForTheOfferPanel()
    {
        var admin = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true);
        using var coordinator = await GetAsync(admin, "/admin/exports/oferty?sort=Title&all=true");
        using var guest = await GetAsync(null, "/admin/exports/oferty");
        using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), "/admin/exports/oferty");

        Assert.Equal(HttpStatusCode.OK, coordinator.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", coordinator.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("oferty_wszystkie_", coordinator.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        Assert.Contains("no-store", coordinator.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        using var zip = new ZipArchive(await coordinator.Content.ReadAsStreamAsync(), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
        Assert.Equal("/Account/Login", guest.Headers.Location?.AbsolutePath);
        Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        Assert.True(await db.AuditEntries.AnyAsync(e => e.UserId == admin.Id && e.Action == AuditAction.Export && e.EntityType == "Offer"));
    }

    [LocalDbFact]
    public async Task EquipmentExportIsAWorkbookWithTotalsAndItems()
    {
        using var coordinator = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true), "/admin/exports/sprzet?all=true");
        using var user = await GetAsync(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.User]), "/admin/exports/sprzet");

        Assert.Equal(HttpStatusCode.OK, coordinator.StatusCode);
        Assert.StartsWith("sprzet_wszystkie_", coordinator.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        using var zip = new ZipArchive(await coordinator.Content.ReadAsStreamAsync(), ZipArchiveMode.Read);
        Assert.NotNull(zip.GetEntry("xl/worksheets/sheet2.xml"));
        Assert.Equal("/Account/AccessDenied", user.Headers.Location?.AbsolutePath);
    }
}