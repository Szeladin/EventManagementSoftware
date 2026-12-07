using Microsoft.EntityFrameworkCore;
using UbbEvents.Domain.Configuration;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static class SettingsSeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct)
    {
        if (await db.AppSettings.AnyAsync(ct))
        {
            return;
        }

        db.AppSettings.Add(AppSettings.CreateDefault());
        await db.SaveChangesAsync(ct);
    }
}