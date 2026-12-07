using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

public static class StartupData
{
    public static async Task SeedAsync(IServiceProvider services, bool requireAdmin = false, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        await IdentitySeeder.SeedAsync(provider, requireAdmin, ct);

        await using var db = await provider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(ct);
        await SettingsSeeder.SeedAsync(db, ct);
        await DictionarySeeder.SeedAsync(db, ct);
        await LocationSeeder.SeedAsync(db, ct);
        await PrivacySeeder.SeedAsync(db, provider.GetRequiredService<TimeProvider>(), ct);
    }

    public static async Task SeedDemoAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        await using var db = await provider.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync(ct);
        await DemoDataSeeder.SeedAsync(db, provider.GetRequiredService<TimeProvider>(), ct);
    }
}