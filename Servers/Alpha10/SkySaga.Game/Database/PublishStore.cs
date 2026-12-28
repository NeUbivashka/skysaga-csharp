using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public sealed record PublishedView(
    Guid WorldId,
    Guid? CopyId,
    PublishSettings Settings,
    DateTimeOffset PublishedAt,
    int Promotions,
    int RewardStage,
    int RewardProgress);

public sealed record UnseenIslandEvents(int Visits, int Likes);

public static class PublishStore
{
    private static PublishedView View(PublishedIsland island) => new(island.WorldId, island.CopyId,
        new PublishSettings([.. island.Tags.Select(tag => (uint)tag)], island.Photos, island.Activity, island.Name),
        island.PublishedAt, island.Promotions, island.RewardStage, island.RewardProgress);

    public static bool HasDemoIsland { get; private set; }

    public static void EnsureDemoIsland()
    {
        using var context = GameDatabase.Context();
        HasDemoIsland = DemoIsland.Ensure(context);

        if (!HasDemoIsland)
            Console.WriteLine($"[Publishing] The name {DemoIsland.OwnerName} is taken, there is no demo island.");
    }

    public static PublishedView? Load(Guid worldId)
    {
        using var context = GameDatabase.Context();
        return context.PublishedIslands.AsNoTracking().SingleOrDefault(i => i.WorldId == worldId) is { } island ? View(island) : null;
    }

    public static List<PublishedView> OwnedBy(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return [.. context.PublishedIslands.AsNoTracking()
            .Where(i => context.Worlds.Any(w => w.Id == i.WorldId && w.OwnerCharacterId == characterId))
            .OrderBy(i => i.FirstPublishedAt).AsEnumerable().Select(View)];
    }

    public static List<Guid> PhotosOf(Guid characterId, IReadOnlyList<Guid> photos)
    {
        using var context = GameDatabase.Context();
        var known = context.Photos.Where(p => p.OwnerCharacterId == characterId && !p.IsAvatar && photos.Contains(p.Id)).Select(p => p.Id).ToHashSet();
        return [.. photos.Where(known.Contains).Distinct()];
    }

    public static (PublishedView Published, Guid? Previous, bool First) Publish(Guid worldId, PublishSettings settings)
        => GameDatabase.Run(async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            var now = DateTimeOffset.UtcNow;
            var original = await context.Worlds.AsNoTracking().SingleAsync(w => w.Id == worldId);
            var island = await context.PublishedIslands.SingleOrDefaultAsync(i => i.WorldId == worldId);
            var first = island is null;
            var previous = island?.CopyId;

            if (island is null)
                context.PublishedIslands.Add(island = new PublishedIsland { WorldId = worldId, FirstPublishedAt = now });

            var copy = new World
            {
                Id = Guid.NewGuid(),
                Kind = original.Kind,
                Template = original.Template,
                TemplateVersion = original.TemplateVersion,
                Seed = original.Seed,
                OwnerCharacterId = original.OwnerCharacterId,
                OwnerGuildId = original.OwnerGuildId,
                PublishedOf = worldId,
                Name = settings.Name,
                MapSpec = original.MapSpec,
                VisitAccess = WorldAccess.Everyone,
                BuildAccess = WorldAccess.Owner,
                CreatedAt = now,
                CaveDisplayPlaced = true,
                MailboxPlaced = true
            };

            context.Worlds.Add(copy);
            island.CopyId = copy.Id;
            island.Name = settings.Name;
            island.Activity = (short)settings.Activity;
            island.Tags = [.. settings.Tags.Select(tag => (long)tag)];
            island.Photos = [.. settings.Photos];
            island.PublishedAt = now;
            island.PublishId++;
            await context.SaveChangesAsync();

            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO voxel_edits (world_id, x, y, z, block)
                SELECT {copy.Id}, x, y, z, block FROM voxel_edits WHERE world_id = {worldId}
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO ore_veins (world_id, x, y, z, kind, material)
                SELECT {copy.Id}, x, y, z, kind, material FROM ore_veins WHERE world_id = {worldId}
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO removed_map_devices (world_id, item_crc, x, y, z)
                SELECT {copy.Id}, item_crc, x, y, z FROM removed_map_devices WHERE world_id = {worldId}
                """);
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO placed_devices (world_id, item_crc, x, y, z, owner_character_id, materials, items, face, yaw, door_open, logic)
                SELECT {copy.Id}, item_crc, x, y, z, owner_character_id, materials, items, face, yaw, door_open, logic
                FROM placed_devices WHERE world_id = {worldId} ORDER BY id
                """);

            await transaction.CommitAsync();
            return (View(island), previous, first);
        });

    public static Guid? Unpublish(Guid worldId)
        => GameDatabase.Run(async context =>
        {
            if (await context.PublishedIslands.SingleOrDefaultAsync(i => i.WorldId == worldId) is not { CopyId: { } copy } island)
                return (Guid?)null;

            island.CopyId = null;
            await context.SaveChangesAsync();
            return copy;
        });

    public static void DeleteOutdatedCopies(Guid? copyId = null)
    {
        using var context = GameDatabase.Context();
        var deleted = context.Worlds
            .Where(w => w.PublishedOf != null && (copyId == null || w.Id == copyId) && !context.PublishedIslands.Any(i => i.CopyId == w.Id))
            .ExecuteDelete();

        if (deleted > 0)
            Console.WriteLine($"[Publishing] {deleted} outdated island copies deleted.");
    }

    public static bool AddVisit(Guid worldId, Guid characterId, bool advanceTrack)
        => GameDatabase.Run(async context =>
        {
            var now = DateTimeOffset.UtcNow;
            var day = DateOnly.FromDateTime(now.UtcDateTime);

            if (await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO island_visits (world_id, character_id, day, visited_at) VALUES ({worldId}, {characterId}, {day}, {now})
                ON CONFLICT DO NOTHING
                """) == 0)
                return false;

            var progress = advanceTrack ? 1 : 0;
            await context.PublishedIslands.Where(i => i.WorldId == worldId).ExecuteUpdateAsync(update => update
                .SetProperty(i => i.UnseenVisits, i => i.UnseenVisits + 1)
                .SetProperty(i => i.RewardProgress, i => i.RewardProgress + progress));
            return true;
        });

    public static bool CountLike(Guid worldId, Guid characterId)
        => GameDatabase.Run(async context =>
        {
            if (await context.IslandLikes.Where(l => l.WorldId == worldId && l.CharacterId == characterId && l.Liked && !l.Counted)
                    .ExecuteUpdateAsync(update => update.SetProperty(l => l.Counted, true)) == 0)
                return false;

            await context.PublishedIslands.Where(i => i.WorldId == worldId)
                .ExecuteUpdateAsync(update => update.SetProperty(i => i.UnseenLikes, i => i.UnseenLikes + 1));
            return true;
        });

    public static UnseenIslandEvents TakeUnseen(Guid characterId)
        => GameDatabase.Run(async context =>
        {
            var islands = await context.PublishedIslands
                .Where(i => (i.UnseenVisits != 0 || i.UnseenLikes != 0) && context.Worlds.Any(w => w.Id == i.WorldId && w.OwnerCharacterId == characterId))
                .ToListAsync();
            var unseen = new UnseenIslandEvents(islands.Sum(i => i.UnseenVisits), islands.Sum(i => i.UnseenLikes));

            foreach (var island in islands)
                (island.UnseenVisits, island.UnseenLikes) = (0, 0);

            await context.SaveChangesAsync();
            return unseen;
        });

    public static List<Guid> FriendsOf(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return [.. context.Friendships.Where(f => f.CharacterId == characterId).Select(f => f.FriendId)];
    }

    public static bool AreFriends(Guid characterId, Guid other)
    {
        using var context = GameDatabase.Context();
        return context.Friendships.Any(f => f.CharacterId == characterId && f.FriendId == other);
    }

    public static (int Visits, int Likes) Totals(Guid characterId)
    {
        using var context = GameDatabase.Context();
        var islands = context.Worlds.Where(w => w.OwnerCharacterId == characterId && w.PublishedOf == null).Select(w => w.Id);
        return (context.IslandVisits.Count(v => islands.Contains(v.WorldId)), context.IslandLikes.Count(l => l.Liked && islands.Contains(l.WorldId)));
    }

    public static bool AddPromotions(Guid worldId, int count)
        => GameDatabase.Run(context => context.PublishedIslands.Where(i => i.WorldId == worldId && i.CopyId != null)
            .ExecuteUpdateAsync(update => update.SetProperty(i => i.Promotions, i => i.Promotions + count))) > 0;

    public static void SetRewardTrack(Guid worldId, int stage, int progress)
        => GameDatabase.Run(context => context.PublishedIslands.Where(i => i.WorldId == worldId)
            .ExecuteUpdateAsync(update => update.SetProperty(i => i.RewardStage, stage).SetProperty(i => i.RewardProgress, progress)));

    public static (bool Engaged, bool Rewarded) EngagementOf(Guid worldId, Guid characterId)
    {
        using var context = GameDatabase.Context();
        var row = context.IslandEngagements.AsNoTracking().SingleOrDefault(e => e.WorldId == worldId && e.CharacterId == characterId);
        return (row is not null, row?.Rewarded == true);
    }

    public static (bool First, bool Rewarded) Engage(Guid worldId, Guid characterId, bool promised)
        => GameDatabase.Run(async context =>
        {
            var row = await context.IslandEngagements.SingleOrDefaultAsync(e => e.WorldId == worldId && e.CharacterId == characterId);
            var island = await context.PublishedIslands.SingleOrDefaultAsync(i => i.WorldId == worldId);
            var first = row is null;

            if (row is null)
                context.IslandEngagements.Add(row = new IslandEngagement { WorldId = worldId, CharacterId = characterId, EngagedAt = DateTimeOffset.UtcNow });

            var rewarded = !row.Rewarded && island is not null && (promised || island.Promotions > 0);

            if (rewarded)
            {
                row.Rewarded = true;
                island!.Promotions = Math.Max(0, island.Promotions - 1);
            }

            await context.SaveChangesAsync();
            return (first, rewarded);
        });
}
