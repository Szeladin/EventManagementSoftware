using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Schedule;
using UbbEvents.Infrastructure;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Seeding;
using UbbEvents.Web;

namespace UbbEvents.IntegrationTests.Database;

public sealed class DatabaseFixture : IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";

    private readonly string name = "UbbEvents_Tests_" + Guid.NewGuid().ToString("N");

    public ServiceProvider Services { get; private set; } = default!;

    public async Task InitializeAsync()
    {
        if (!LocalDb.IsAvailable)
        {
            return;
        }

        Services = Build(AdminEmail, "Admin123!test");

        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        }

        await StartupData.SeedAsync(Services);
    }

    public ServiceProvider Build(string adminEmail, string adminPassword, IReadOnlyDictionary<string, string?>? settings = null)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = LocalDb.Connection(name),
                ["InitialAdmin:Email"] = adminEmail,
                ["InitialAdmin:Password"] = adminPassword,
            })
            .AddInMemoryCollection(settings ?? new Dictionary<string, string?>())
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config);
        services.AddSingleton<TimeProvider>(TestClock.Instance);
        services.AddScoped<IEmailComposer, TestEmailComposer>();
        services.AddSingleton<IOfferLinks, TestOfferLinks>();
        services.AddSingleton<IReservationLinks, TestReservationLinks>();
        services.AddIdentityCore<ApplicationUser>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();
        return services.BuildServiceProvider();
    }

    public async Task DisposeAsync()
    {
        if (Services is null)
        {
            return;
        }

        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
        }

        await Services.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "LocalDb";
}