using Microsoft.EntityFrameworkCore;
using UbbEvents.Domain.Locations;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static class LocationSeeder
{
    private static readonly (string Building, string[] Rooms)[] Defaults =
    [
        ("Budynek A", ["A016", "A019", "A021B", "A220", "A224", "A304A", "A321"]),
        ("Budynek B", ["B013A", "B105", "B105A", "B106", "B206", "B209", "B210", "B27", "B310"]),
        ("Budynek H", ["H5"]),
        ("Budynek L",
        [
            "L006", "L010/2", "L120", "L128", "L131", "L132", "L134", "L134A", "L135", "L136",
            "L136A", "L137", "L138", "L143", "L222A", "L229", "L229A", "L230", "L231", "L231A",
            "L232", "L233A", "L245", "L318", "L320A", "L323", "L324", "L324A", "L331", "L331A",
            "L334", "L334A", "L339", "L406", "L412", "L428", "L431", "L433",
        ]),
    ];

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct)
    {
        if (await db.Buildings.AnyAsync(ct))
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        foreach (var (name, rooms) in Defaults)
        {
            var building = Building.Create(name, null);
            db.Add(building);

            await db.SaveChangesAsync(ct);
            db.AddRange(rooms.Select(room => Location.CreatePermanent(building.Id, room, null)));
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}