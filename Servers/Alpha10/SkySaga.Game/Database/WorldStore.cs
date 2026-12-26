using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public static class WorldStore
{
    public const uint DefaultSeed = WorldCatalog.DefaultSeed;

    public static WorldInfo? Load(Guid worldId)
    {
        using var context = GameDatabase.Context();
        var world = context.Worlds.AsNoTracking().SingleOrDefault(w => w.Id == worldId);

        return world is null ? null : ToInfo(context, world);
    }

    public static WorldInfo Hub()
    {
        using var context = GameDatabase.Context();
        return ToInfo(context, WorldCatalog.Hub(context, TemplateStore.DataDirectory));
    }

    public static WorldInfo HomeIsland(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return ToInfo(context, WorldCatalog.HomeIsland(context, TemplateStore.DataDirectory, characterId));
    }

    public static Guid AddHomeIsland(Guid characterId, HomeIslandDeed deed)
    {
        using var context = GameDatabase.Context();
        WorldCatalog.HomeIsland(context, TemplateStore.DataDirectory, characterId);
        var island = WorldCatalog.ExtraHomeIsland(context, TemplateStore.DataDirectory, characterId, deed);

        context.SaveChanges();
        return island.Id;
    }

    public static WorldInfo Instance(WorldKind kind, Guid ownerCharacterId, MapSpec? spec = null)
    {
        using var context = GameDatabase.Context();
        var ownerName = context.Characters.Where(c => c.Id == ownerCharacterId).Select(c => c.Name).SingleOrDefault();

        var template = kind == WorldKind.Adventure && spec is not null ? SkySaga.Game.Managers.World.MapSettings.AdventureTemplate(TemplateStore.DataDirectory, spec) : null;

        return new WorldInfo(Guid.NewGuid(), kind, template ?? WorldCatalog.Template(TemplateStore.DataDirectory, kind), null, spec?.Seed ?? DefaultSeed, ownerCharacterId, ownerName,
            WorldAccess.Owner, WorldAccess.Owner, spec);
    }

    public static WorldInfo Match(Guid id, GameQueueInfo queue, IReadOnlyList<Guid> participants, Guid? group)
    {
        var kind = GameQueueTable.WorldKindOf(queue);
        var dungeon = EndGameTable.ForQueue(queue.Name);
        var spec = dungeon is null ? null : MapSpecCatalog.For(TemplateStore.DataDirectory).Find(dungeon.MapSpec);

        return new(id, kind, dungeon?.Template ?? WorldCatalog.Template(TemplateStore.DataDirectory, kind), null, DefaultSeed, null, null,
            WorldAccess.Owner, WorldAccess.Owner, spec is null ? null : SkySaga.Game.Managers.World.MapSettings.SpecOf(spec, DefaultSeed),
            Participants: participants, GroupId: dungeon is null ? null : group);
    }

    public static (Guid? WorldId, bool Customised, bool FtueCompleted)? Character(Guid characterId)
    {
        using var context = GameDatabase.Context();
        var character = context.Characters.AsNoTracking().Where(c => c.Id == characterId)
            .Select(c => new { c.CurrentWorldId, c.IsCustomised, c.FtueCompleted }).SingleOrDefault();

        return character is null ? null : (character.CurrentWorldId, character.IsCustomised, character.FtueCompleted);
    }

    public static void WorldLoaded(WorldInfo world, MapSpec spec)
    {
        using var context = GameDatabase.Context();
        var row = context.LoadedWorlds.Find(world.Id);

        if (row is null)
            context.LoadedWorlds.Add(row = new LoadedWorld { WorldId = world.Id, MapSpec = "" });

        row.Kind = world.Kind;
        row.OwnerCharacterId = world.OwnerCharacterId;
        row.MapSpec = MapSettings.ToJson(spec);
        row.LoadedAt = DateTimeOffset.UtcNow;
        context.SaveChanges();
    }

    public static void WorldUnloaded(WorldInfo world)
    {
        if (world.IsShared && !world.IsCopy && !world.IsStudio)
            return;

        using var context = GameDatabase.Context();
        context.LoadedWorlds.Where(w => w.WorldId == world.Id).ExecuteDelete();

        if (world.IsCopy)
            PublishStore.DeleteOutdatedCopies(world.Id);

        if (world.IsStudio)
            BlueprintStore.DeleteDestroyedStudios(world.Id);
    }

    public static void CompleteFtue(Guid characterId)
    {
        using var context = GameDatabase.Context();
        context.Characters.Where(c => c.Id == characterId)
            .ExecuteUpdate(update => update.SetProperty(c => c.FtueCompleted, true));
    }

    public static void SetCurrentWorld(Guid characterId, Guid worldId)
    {
        using var context = GameDatabase.Context();
        context.Characters.Where(c => c.Id == characterId)
            .ExecuteUpdate(update => update.SetProperty(c => c.CurrentWorldId, worldId));
    }

    public static void SetOnline(Guid characterId, Guid worldId)
    {
        using var context = GameDatabase.Context();
        context.Characters.Where(c => c.Id == characterId)
            .ExecuteUpdate(update => update.SetProperty(c => c.OnlineWorldId, worldId));
    }

    public static Guid? OnlineWorld(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return context.Characters.AsNoTracking().Where(c => c.Id == characterId).Select(c => c.OnlineWorldId).SingleOrDefault();
    }

    public static void SetOffline(Guid characterId, Guid worldId)
    {
        using var context = GameDatabase.Context();
        context.Characters.Where(c => c.Id == characterId && c.OnlineWorldId == worldId)
            .ExecuteUpdate(update => update.SetProperty(c => c.OnlineWorldId, (Guid?)null));
    }

    public static void ClearOnline()
    {
        using var context = GameDatabase.Context();
        context.Characters.Where(c => c.OnlineWorldId != null)
            .ExecuteUpdate(update => update.SetProperty(c => c.OnlineWorldId, (Guid?)null));
    }

    public static bool CanBuild(WorldInfo info, Guid characterId)
    {
        if (info.CanBuild(characterId))
            return true;

        if (info.IsCopy || info.Kind is not (WorldKind.Island or WorldKind.BlueprintStudio) || info.OwnerCharacterId is not { } owner)
            return false;

        using var context = GameDatabase.Context();

        return context.BuildPermissions.Any(p => p.OwnerId == owner && p.GranteeId == characterId) || FriendsCanBuild(context, info.Id, owner, characterId);
    }

    public static bool FriendsCanBuild(WorldInfo info, Guid characterId)
    {
        if (info.IsCopy || info.Kind is not (WorldKind.Island or WorldKind.BlueprintStudio) || info.OwnerCharacterId is not { } owner)
            return false;

        using var context = GameDatabase.Context();

        return FriendsCanBuild(context, info.Id, owner, characterId);
    }

    private static bool FriendsCanBuild(Data.SkySagaDbContext context, Guid worldId, Guid owner, Guid characterId)
        => context.Worlds.Any(w => w.Id == worldId && w.BuildAccess == WorldAccess.Friends)
            && context.Friendships.Any(f => f.CharacterId == owner && f.FriendId == characterId);

    public static void Visited(Guid worldId)
    {
        var now = DateTimeOffset.UtcNow;

        GameDatabase.Enqueue(context => context.Worlds.Where(w => w.Id == worldId)
            .ExecuteUpdateAsync(update => update.SetProperty(w => w.LastVisitedAt, now)));
    }

    private static WorldInfo ToInfo(Data.SkySagaDbContext context, World world)
    {
        var ownerName = world.OwnerCharacterId is { } owner
            ? context.Characters.Where(c => c.Id == owner).Select(c => c.Name).SingleOrDefault()
            : world.OwnerGuildId is { } guild
                ? context.Guilds.Where(g => g.Id == guild).Select(g => g.Name).SingleOrDefault()
                : null;
        var spec = MapSpecCatalog.For(TemplateStore.DataDirectory).Find(world.MapSpec);

        return new WorldInfo(world.Id, world.Kind, world.Template, world.TemplateVersion, (uint)world.Seed,
            world.OwnerCharacterId, ownerName, world.VisitAccess, world.BuildAccess, spec is null ? null : MapSettings.SpecOf(spec, (uint)world.Seed), world.OwnerGuildId, world.PublishedOf);
    }

    public static List<(int X, int Y, int Z, byte Block)> LoadVoxelEdits(Guid worldId)
    {
        using var context = GameDatabase.Context();

        return [.. context.VoxelEdits.AsNoTracking()
            .Where(e => e.WorldId == worldId)
            .Select(e => new { e.X, e.Y, e.Z, e.Block })
            .AsEnumerable()
            .Select(e => (e.X, e.Y, e.Z, (byte)e.Block))];
    }

    public static void SaveVoxelEdit(Guid worldId, int x, int y, int z, byte block)
    {
        GameDatabase.Enqueue(context => context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO voxel_edits (world_id, x, y, z, block) VALUES ({worldId}, {x}, {y}, {z}, {(short)block})
            ON CONFLICT (world_id, x, y, z) DO UPDATE SET block = excluded.block
            """));
    }

    public static void SaveVoxelEdits(Guid worldId, IReadOnlyCollection<(Vector3Int Position, byte Block)> voxels)
    {
        var (x, y, z) = (voxels.Select(v => v.Position.X).ToArray(), voxels.Select(v => v.Position.Y).ToArray(), voxels.Select(v => v.Position.Z).ToArray());
        var blocks = voxels.Select(v => (short)v.Block).ToArray();

        GameDatabase.Enqueue(context => context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO voxel_edits (world_id, x, y, z, block) SELECT {worldId}, e.x, e.y, e.z, e.block FROM unnest({x}, {y}, {z}, {blocks}) AS e(x, y, z, block)
            ON CONFLICT (world_id, x, y, z) DO UPDATE SET block = excluded.block
            """));
    }

    public static void EnsureOreVeins(Guid worldId)
    {
        using var context = GameDatabase.Context();
        WorldCatalog.EnsureOreVeins(context, TemplateStore.DataDirectory, worldId);
    }

    public static void EnsureCaveDisplay(Guid worldId)
    {
        using var context = GameDatabase.Context();
        WorldCatalog.EnsureOreVeins(context, TemplateStore.DataDirectory, worldId);
        WorldCatalog.EnsureCaveDisplay(context, TemplateStore.DataDirectory, worldId);
    }

    public static void EnsureMailbox(Guid worldId)
    {
        using var context = GameDatabase.Context();
        WorldCatalog.EnsureMailbox(context, TemplateStore.DataDirectory, worldId);
    }

    public static List<OreVein> LoadOreVeins(Guid worldId)
    {
        using var context = GameDatabase.Context();

        return [.. context.OreVeins.AsNoTracking().Where(vein => vein.WorldId == worldId)];
    }

    public static List<RemovedMapDevice> LoadRemovedMapDevices(Guid worldId)
    {
        using var context = GameDatabase.Context();

        return [.. context.RemovedMapDevices.AsNoTracking().Where(device => device.WorldId == worldId)];
    }

    public static void AddRemovedMapDevice(Guid worldId, uint itemCrc, int x, int y, int z)
    {
        GameDatabase.Enqueue(async context =>
        {
            context.RemovedMapDevices.Add(new RemovedMapDevice { WorldId = worldId, ItemCrc = itemCrc, X = x, Y = y, Z = z });
            await context.SaveChangesAsync();
        });
    }

    public static List<PlacedDevice> LoadDevices(Guid worldId)
    {
        using var context = GameDatabase.Context();

        return [.. context.PlacedDevices.AsNoTracking().Where(d => d.WorldId == worldId).OrderBy(d => d.Id)];
    }

    public static void SaveDevices(Guid worldId, IEnumerable<PlacedDevice> devices)
    {
        var snapshot = devices.Select(d => new PlacedDevice
        {
            WorldId = worldId,
            ItemCrc = d.ItemCrc,
            X = d.X,
            Y = d.Y,
            Z = d.Z,
            OwnerCharacterId = d.OwnerCharacterId,
            Materials = d.Materials,
            Items = d.Items,
            Face = d.Face,
            Yaw = d.Yaw,
            DoorOpen = d.DoorOpen,
            Logic = d.Logic,
            ReferenceId = d.ReferenceId
        }).ToList();

        GameDatabase.Enqueue(async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync();
            await context.PlacedDevices.Where(d => d.WorldId == worldId).ExecuteDeleteAsync();
            context.PlacedDevices.AddRange(snapshot);
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        });
    }

    public static Dictionary<Guid, float[]> LoadCheckpoints(Guid worldId)
    {
        using var context = GameDatabase.Context();

        return context.Checkpoints.AsNoTracking()
            .Where(c => c.WorldId == worldId)
            .ToDictionary(c => c.CharacterId, c => new[] { c.X, c.Y, c.Z });
    }

    public static void SaveCheckpoint(Guid worldId, Guid characterId, float x, float y, float z)
    {
        GameDatabase.Enqueue(context => context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO checkpoints (world_id, character_id, x, y, z) VALUES ({worldId}, {characterId}, {x}, {y}, {z})
            ON CONFLICT (world_id, character_id) DO UPDATE SET x = excluded.x, y = excluded.y, z = excluded.z
            """));
    }
}
