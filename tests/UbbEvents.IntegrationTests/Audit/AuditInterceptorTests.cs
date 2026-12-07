using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Audit;

[Collection(DatabaseCollection.Name)]
public sealed class AuditInterceptorTests(DatabaseFixture fixture)
{
    private async Task<List<AuditEntry>> EntriesAsync(string entityType, string entityId)
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        return await db.AuditEntries.AsNoTracking()
            .Where(e => e.EntityType == entityType && e.EntityId == entityId)
            .OrderBy(e => e.Id)
            .ToListAsync();
    }

    private async Task<int> SaveUnitAsync(int? id, string name, string? nameEn)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<SaveDictionaryEntry>()
            .ExecuteAsync(new DictionaryEntryInput(DictionaryKind.Unit, id, name, nameEn, 10));
        return result.Value;
    }

    [LocalDbFact]
    public async Task ChangesAreRecordedWithAuthorAndValues()
    {
        var name = $"Wydział {Guid.NewGuid():N}"[..20];
        int id;
        using (TestActors.AsAdmin("actor-1"))
        {
            id = await SaveUnitAsync(null, name, null);
            await SaveUnitAsync(id, name, "Faculty");
            await SaveUnitAsync(id, name, "Faculty");
        }

        var entries = await EntriesAsync(AuditEntities.Unit, id.ToString(System.Globalization.CultureInfo.InvariantCulture));

        Assert.Equal([AuditAction.Create, AuditAction.Update], entries.Select(e => e.Action));
        Assert.All(entries, e => Assert.Equal("actor-1", e.UserId));
        Assert.Contains(entries[0].Changes!, c => c.Field == "NamePl" && c.After == name);
        Assert.Equal([new AuditChange("NameEn", null, "Faculty")], entries[1].Changes!);
    }

    [LocalDbFact]
    public async Task AccountChangesHidePersonalDataAndRolesAreRecorded()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        using var actor = TestActors.AsAdmin();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = TestUsers.NewEmail();
        var user = new ApplicationUser { UserName = email, Email = email };
        var account = Account.Register(user.Id, "Anna", "Nowak", Language.Pl, TestData.Now);

        db.Accounts.Add(account);
        await users.CreateAsync(user, "Probe-Test-9876!");
        account.Rename("Joanna", "Nowak");
        await db.SaveChangesAsync();
        await users.AddToRolesAsync(user, [BuiltInRoles.Coordinator, BuiltInRoles.ChiefCoordinator]);

        var entries = await EntriesAsync(AuditEntities.Account, user.Id);
        Assert.Equal(
            [AuditAction.Create, AuditAction.Update, AuditAction.RoleChanged, AuditAction.RoleChanged], entries.Select(e => e.Action));

        var created = entries[0].Changes!;
        Assert.Contains(created, c => c is { Field: "Email", Hidden: true, After: null });
        Assert.Contains(created, c => c is { Field: "PasswordHash", Hidden: true, After: null });
        Assert.Contains(created, c => c is { Field: "FirstName", Hidden: true, After: null });
        Assert.Contains(created, c => c is { Field: "Language", After: "Pl" });
        Assert.DoesNotContain(entries.SelectMany(e => e.Changes ?? []), c => c.Before == "Anna" || c.After == "Anna" || c.After == user.Email);
        Assert.Equal([new AuditChange("FirstName", Hidden: true)], entries[1].Changes!);
    }
}
