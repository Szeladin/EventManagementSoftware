using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.RegularExpressions;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed partial class PersonalDataDownloadTests(AppFactory factory)
{
    private const string Path = "/Account/Manage/DownloadPersonalData";

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    private static async Task<string> TokenAsync(HttpClient client) =>
        AntiforgeryToken().Match(await client.GetStringAsync("/Account/Manage/PersonalData")).Groups[1].Value;

    [LocalDbFact]
    public async Task GuestIsSentToLogin()
    {
        using var response = await factory.ClientFor().PostAsync(Path, null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location?.AbsolutePath, StringComparison.OrdinalIgnoreCase);
    }

    [LocalDbFact]
    public async Task OwnDataIsDownloadedAndRecorded()
    {
        var user = await TestUsers.CreateAsync(factory.Services, "Ewa", "Pobierająca");

        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));
        var token = await TokenAsync(client);
        using var withoutToken = await client.PostAsync(Path, new FormUrlEncodedContent([]));
        using var response = await client.PostAsync(
            Path, new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.Equal(HttpStatusCode.BadRequest, withoutToken.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        Assert.Contains(user.Email!, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        await using var db = await factory.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var entry = await db.AuditEntries.AsNoTracking()
            .SingleAsync(e => e.EntityType == AuditEntities.Account && e.EntityId == user.Id && e.Action == AuditAction.Export);
        Assert.Equal(user.Id, entry.UserId);
    }

    [LocalDbFact]
    public async Task LogoutReturnsToTheGivenLocalAddress()
    {
        var user = await TestUsers.CreateAsync(factory.Services, "Ewa", "Wylogowana");
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));
        var token = await TokenAsync(client);

        using var response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["returnUrl"] = "/program",
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/program", response.Headers.Location?.OriginalString);
    }

    [LocalDbFact]
    public async Task LogoutReloadsOpenPagesOfTheAccount()
    {
        var user = await TestUsers.CreateAsync(factory.Services, "Ewa", "Wylogowana");
        var client = factory.ClientFor(new TestUser(user.Id, [BuiltInRoles.User]));
        var token = await TokenAsync(client);
        var changes = factory.Services.GetRequiredService<IAccessChanges>();
        var notified = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Record(string id, bool ended)
        {
            if (id == user.Id)
            {
                notified.TrySetResult(ended);
            }
        }

        changes.UserChanged += Record;
        try
        {
            using var response = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
            }));

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.True(await notified.Task.WaitAsync(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            changes.UserChanged -= Record;
        }
    }
}
