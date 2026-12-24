using SkySaga.Data.Entities;

namespace SkySaga.Data;

public static class InitialMailbox
{
    private const string Item = "Mailbox";
    private const byte OnFloor = 2;
    private const int MinRadius = 7;
    private const int MaxRadius = 24;
    private const int MaxHeightDifference = 3;
    private const int Clearance = 1;
    private const int Height = 3;

    public static void AddToExisting(SkySagaDbContext db, World island, byte[] template)
    {
        if (InitialOreVeins.ReadSite(db, island, template) is not { } site)
            return;

        if (FindSpot(site, [.. site.Entities, .. db.OreVeins.Where(vein => vein.WorldId == island.Id).Select(vein => new ValueTuple<int, int, int>(vein.X, vein.Y, vein.Z))]) is { } spot)
        {
            db.PlacedDevices.Add(new PlacedDevice
            {
                WorldId = island.Id,
                ItemCrc = InitialOreVeins.NameCrc(Item),
                X = spot.X,
                Y = spot.Y,
                Z = spot.Z,
                OwnerCharacterId = island.OwnerCharacterId,
                Face = OnFloor
            });
            Console.WriteLine($"[WorldCatalog] Island {island.Id}: mailbox at ({spot.X}, {spot.Y}, {spot.Z}).");
        }
        else
        {
            Console.WriteLine($"[WorldCatalog] No safe space found for the mailbox on island {island.Id}.");
        }

        island.MailboxPlaced = true;
    }

    private static (int X, int Y, int Z)? FindSpot(InitialOreVeins.IslandSite site, List<(int X, int Y, int Z)> occupied)
    {
        for (var radius = MinRadius; radius <= MaxRadius; radius++)
        for (var dz = -radius; dz <= radius; dz++)
        for (var dx = -radius; dx <= radius; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius)
                continue;

            for (var dy = 0; dy <= MaxHeightDifference; dy++)
            {
                if (Fits(site, occupied, (site.Arrival.X + dx, site.Arrival.Y + dy, site.Arrival.Z + dz)))
                    return (site.Arrival.X + dx, site.Arrival.Y + dy, site.Arrival.Z + dz);

                if (Fits(site, occupied, (site.Arrival.X + dx, site.Arrival.Y - dy, site.Arrival.Z + dz)))
                    return (site.Arrival.X + dx, site.Arrival.Y - dy, site.Arrival.Z + dz);
            }
        }

        return null;
    }

    private static bool Fits(InitialOreVeins.IslandSite site, List<(int X, int Y, int Z)> occupied, (int X, int Y, int Z) spot)
    {
        if (spot.X <= Clearance || spot.X >= site.Size.X - Clearance || spot.Z <= Clearance || spot.Z >= site.Size.Z - Clearance
            || spot.Y < 1 || spot.Y + Height > site.Size.Y
            || occupied.Any(other => Math.Abs(other.X - spot.X) <= 2 && Math.Abs(other.Y - spot.Y) <= 2 && Math.Abs(other.Z - spot.Z) <= 2))
            return false;

        for (var x = spot.X - Clearance; x <= spot.X + Clearance; x++)
        for (var z = spot.Z - Clearance; z <= spot.Z + Clearance; z++)
        {
            if (!site.Voxels.Contains((x, spot.Y - 1, z))
                || Enumerable.Range(0, Height).Any(height => site.Voxels.Contains((x, spot.Y + height, z))))
                return false;
        }

        return true;
    }
}
