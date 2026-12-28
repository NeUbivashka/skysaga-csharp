using Microsoft.EntityFrameworkCore;
using SkySaga.Data.Entities;

namespace SkySaga.Data;

public static class DemoIsland
{
    public const string OwnerName = "SkySaga";
    public const string IslandName = "Demo UGC";
    private const string Template = "RaceIslandDemo";
    private const string MapSpec = "MapSpec_Home_Island_Flat_Adventure_Forest_Red";
    private const short RaceActivity = 1;
    private const int Promotions = 1_000_000;

    public static readonly Guid WorldId = new("5c0a10de-0000-4000-8000-0000000000d1");
    private static readonly Guid CopyId = new("5c0a10de-0000-4000-8000-0000000000d2");
    private static readonly Guid AccountId = new("5c0a10de-0000-4000-8000-0000000000d3");
    public static readonly Guid CharacterId = new("5c0a10de-0000-4000-8000-0000000000d4");
    private static readonly DateTimeOffset PublishedAt = new(2017, 2, 9, 12, 0, 0, TimeSpan.Zero);

    public static bool Ensure(SkySagaDbContext db)
    {
        if (!db.Characters.Any(character => character.Id == CharacterId))
        {
            if (db.Characters.Any(character => character.Name == OwnerName) || db.Accounts.Any(account => account.Username == OwnerName))
                return db.PublishedIslands.Any(island => island.WorldId == WorldId);

            db.Accounts.Add(new Account { Id = AccountId, Username = OwnerName, CreatedAt = PublishedAt });
            db.Characters.Add(new Character
            {
                Id = CharacterId, AccountId = AccountId, Name = OwnerName, IsCustomised = true, FtueCompleted = true, CreatedAt = PublishedAt
            });
            db.SaveChanges();
        }

        foreach (var (id, publishedOf) in new[] { (WorldId, (Guid?)null), (CopyId, WorldId) })
            if (!db.Worlds.Any(world => world.Id == id))
            {
                db.Worlds.Add(new World
                {
                    Id = id,
                    Kind = WorldKind.Island,
                    Template = Template,
                    OwnerCharacterId = CharacterId,
                    PublishedOf = publishedOf,
                    Name = IslandName,
                    MapSpec = MapSpec,
                    VisitAccess = publishedOf is null ? WorldAccess.Owner : WorldAccess.Everyone,
                    BuildAccess = WorldAccess.Owner,
                    CreatedAt = PublishedAt,
                    CaveDisplayPlaced = true,
                    MailboxPlaced = true
                });
                db.SaveChanges();
            }

        var published = db.PublishedIslands.SingleOrDefault(island => island.WorldId == WorldId);

        if (published is null)
            db.PublishedIslands.Add(published = new PublishedIsland { WorldId = WorldId, FirstPublishedAt = PublishedAt, PublishId = 1 });

        published.CopyId = CopyId;
        published.Name = IslandName;
        published.Activity = RaceActivity;
        published.PublishedAt = PublishedAt;
        published.Promotions = Promotions;
        published.Featured = true;
        db.SaveChanges();
        return true;
    }
}
