using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Reflection;
using UbbEvents.Application.Audit;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Audit;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.IntegrationTests.Audit;

public sealed class AuditCatalogTests
{
    private static readonly IModel Model = CreateModel();

    private static IModel CreateModel()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=.;Database=Model").Options);
        return db.Model;
    }

    [Fact]
    public void EveryAuditedTypeIsMappedToDatabase()
    {
        var unmapped = AuditCatalog.Rules.Keys.Where(type => Model.FindEntityType(type) is null).Select(type => type.Name);

        Assert.Empty(unmapped);
    }

    [Fact]
    public void EveryNamedFieldExistsInDatabaseModel()
    {
        var missing = new List<string>();
        foreach (var (type, rule) in AuditCatalog.Rules)
        {
            var names = (rule.Hidden ?? []).Concat(rule.Context ?? []).Concat(rule.Ignored ?? []);
            if (rule.IdProperty is { } id)
            {
                names = names.Append(id);
            }

            var entity = Model.FindEntityType(type);
            missing.AddRange(names.Where(name => entity?.FindProperty(name) is null).Select(name => $"{type.Name}.{name}"));
        }

        Assert.Empty(missing);
    }

    [Fact]
    public void EveryAlwaysIgnoredFieldExistsSomewhere()
    {
        var unused = AuditPolicy.AlwaysIgnored.Where(name =>
            !AuditCatalog.Rules.Keys.Any(type => Model.FindEntityType(type)?.FindProperty(name) is not null));

        Assert.Empty(unused);
    }

    [Fact]
    public void AccountHidesPersonalDataAndPassword()
    {
        var login = AuditCatalog.Find(typeof(ApplicationUser))!;
        var account = AuditCatalog.Find(typeof(Account))!;

        Assert.All(["Email", "UserName", "PasswordHash"], field => Assert.True(login.Hides(field)));
        Assert.True(login.Ignores("SecurityStamp"));
        Assert.All(["FirstName", "LastName"], field => Assert.True(account.Hides(field)));
        Assert.Equal(AuditEntities.Account, account.Entity);
    }

    [Fact]
    public void EveryPersonalFieldOfAccountIsHidden()
    {
        var rule = AuditCatalog.Find(typeof(ApplicationUser))!;
        var personal = typeof(ApplicationUser).GetProperties()
            .Where(p => p.IsDefined(typeof(ProtectedPersonalDataAttribute))
                || (p.DeclaringType == typeof(ApplicationUser) && p.IsDefined(typeof(PersonalDataAttribute))))
            .Select(p => p.Name)
            .ToList();

        Assert.NotEmpty(personal);
        Assert.All(personal, field => Assert.True(rule.Hides(field), $"{field} nie jest ukryte w dzienniku"));
    }
}