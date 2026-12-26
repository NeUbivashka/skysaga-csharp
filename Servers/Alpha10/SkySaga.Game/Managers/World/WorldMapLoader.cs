using System.Linq;

namespace SkySaga.Game.Managers.World;

using SkySaga.Game.Database;

public static class WorldMapLoader
{
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static bool TryLoad(IMapChunkManager chunkManager, WorldInfo world, IDictionary<Vector3Int, float> voxelDamage, out MapDefinition? definition, out List<WorldMapEntityData> entities)
    {
        ArgumentNullException.ThrowIfNull(chunkManager);

        definition = null;
        entities = [];

        var source = world.TemplateVersion is { } version ? $"{world.Template} version {version[..12]}" : world.Template;

        WorldMapData? data;

        try
        {
            data = JsonSerializer.Deserialize<WorldMapData>(TemplateStore.Read(world), _jsonOptions);
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException)
        {
            Console.WriteLine($"[WorldMapLoader] Failed to read {source}: {ex.Message}");
            return false;
        }

        if (data is null || data.Voxels is null || data.Voxels.Count == 0)
        {
            Console.WriteLine($"[WorldMapLoader] {source} has no voxels, ignoring.");
            return false;
        }

        int sizeX = Math.Clamp(data.MapSizeChunks.X, 1, 32);
        int sizeY = Math.Clamp(data.MapSizeChunks.Y, 1, 7);
        int sizeZ = Math.Clamp(data.MapSizeChunks.Z, 1, 32);

        if (Environment.GetEnvironmentVariable("SKYSAGA_MAP_SIZE") is { } sizeOverride
            && sizeOverride.Split(',') is [var ox, var oy, var oz]
            && int.TryParse(ox, out var sx) && int.TryParse(oy, out var sy) && int.TryParse(oz, out var sz))
        {
            sizeX = Math.Clamp(sx, 1, 32);
            sizeY = Math.Clamp(sy, 1, 7);
            sizeZ = Math.Clamp(sz, 1, 32);
            Console.WriteLine($"[WorldMapLoader] SKYSAGA_MAP_SIZE - chunk bounds {sizeX}x{sizeY}x{sizeZ}.");
        }

        var spec = world.Spec ?? MapSpec.For(world.Kind, world.Seed);

        if (world.IsAdventure || world.HasTemporaryInventory)
            MapSettings.Apply(spec, data);

        if (TerrainGenerator.Applies(world, spec))
            return Generate(chunkManager, world, spec, data, out definition, out entities);

        var genericBlocks = MapSettings.GenericBlocks(spec, data);

        int placed = 0;
        int skippedOutOfBounds = 0;

        foreach (var voxel in data.Voxels)
        {
            var chunkPos = new Vector3Int(
                FloorDiv(voxel.X, 32),
                FloorDiv(voxel.Y, 32),
                FloorDiv(voxel.Z, 32));

            if (chunkPos.X < 0 || chunkPos.X >= sizeX ||
                chunkPos.Y < 0 || chunkPos.Y >= sizeY ||
                chunkPos.Z < 0 || chunkPos.Z >= sizeZ)
            {
                skippedOutOfBounds++;
                continue;
            }

            int localX = Mod(voxel.X, 32);
            int localY = Mod(voxel.Y, 32);
            int localZ = Mod(voxel.Z, 32);

            var block = genericBlocks.TryGetValue(voxel.Block, out var genericBlock) ? genericBlock : voxel.Block;
            var chunk = chunkManager.GetOrCreateChunk(chunkPos);
            chunk.SetVoxel(localX, localY, localZ, block, voxel.Meta);
            placed++;

            if (voxel.Health is { } health)
            {
                if (VoxelTable.TryGet(block, out var stats) && stats.IsDiggable && health >= 1 && health < stats.Durability)
                    voxelDamage[new Vector3Int(voxel.X, voxel.Y, voxel.Z)] = stats.Durability - health;
                else
                    Console.WriteLine($"[WorldMapLoader] Ignoring health {health} at ({voxel.X}, {voxel.Y}, {voxel.Z}): block {voxel.Block} needs 1..durability-1 and must be diggable.");
            }
        }

        for (int cx = 0; cx < sizeX; cx++)
            for (int cy = 0; cy < sizeY; cy++)
                for (int cz = 0; cz < sizeZ; cz++)
                    chunkManager.GetOrCreateChunk(new Vector3Int(cx, cy, cz));

        if (Environment.GetEnvironmentVariable("SKYSAGA_SOLID_FLOOR") == "1")
        {
            for (int cx = 0; cx < sizeX; cx++)
                for (int cz = 0; cz < sizeZ; cz++)
                {
                    var chunk = chunkManager.GetOrCreateChunk(new Vector3Int(cx, 0, cz));
                    for (int x = 0; x < 32; x++)
                        for (int y = 0; y < 32; y++)
                            for (int z = 0; z < 32; z++)
                                chunk.SetVoxel(x, y, z, 1, 0);
                }

            Console.WriteLine("[WorldMapLoader] SKYSAGA_SOLID_FLOOR - bottom chunk layer filled solid.");
        }

        if (world.IsStudio)
            spec.Searchable[MapSpec.MapSizeSlot] = MapSpec.BlueprintStudioMapSizeIndex;
        else if (!spec.IsFtue && (sizeX, sizeY, sizeZ) == (6, 4, 6))
            spec.Searchable[MapSpec.MapSizeSlot] = MapSpec.HomeIslandMapSizeIndex;
        else if (MapSpec.TryGetMapSizeWireIndex(sizeX, sizeY, sizeZ, out var mapSizeIndex))
            spec.Searchable[MapSpec.MapSizeSlot] = mapSizeIndex;
        else
            Console.WriteLine($"[WorldMapLoader] No GeoData MapSize for {sizeX}x{sizeY}x{sizeZ} chunks - "
                + $"the client will assume slot {spec.Searchable[MapSpec.MapSizeSlot]}. Use a listed size.");

        definition = new MapDefinition
        {
            MapSizeChunks = new Vector3Int(sizeX, sizeY, sizeZ),

            Spec = spec,
            GameMode = (uint)world.GameMode,
            GameQueueCRC = world.IsMatch ? Util.ComputeCrc32(EndGameTable.ForTemplate(world.Template)?.Queue ?? world.GameMode.ToString()) : null,
            GroupLock = world.GroupId,
            AdventureType = "Adventure",

            MapFileName = "TestMap"
        };

        if (data.Entities is not null)
            entities = data.Entities;

        Console.WriteLine(
            $"[WorldMapLoader] Loaded {source} for {world.Kind} {world.Id}: {placed} voxels placed, {entities.Count} entities" +
            (skippedOutOfBounds > 0 ? $", {skippedOutOfBounds} voxels skipped (out of {sizeX}x{sizeY}x{sizeZ} chunk bounds)" : ""));

        return true;
    }

    private static bool Generate(IMapChunkManager chunkManager, WorldInfo world, MapSpec spec, WorldMapData data, out MapDefinition definition, out List<WorldMapEntityData> entities)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var creatures = (data.Entities ?? []).Where(entity => entity.TreeType is null && entity.Name is not ("SeaLevel" or "Airship")).Select(entity => entity.Name).Distinct().ToList();
        var terrain = TerrainGenerator.Build(chunkManager, spec, (int)world.Seed, creatures);

        if (MapSpec.TryGetMapSizeWireIndex(terrain.SizeChunks.X, terrain.SizeChunks.Y, terrain.SizeChunks.Z, out var mapSizeIndex))
            spec.Searchable[MapSpec.MapSizeSlot] = mapSizeIndex;

        definition = new MapDefinition
        {
            MapSizeChunks = terrain.SizeChunks,
            Spec = spec,
            GameMode = (uint)world.GameMode,
            AdventureType = "Adventure",
            MapFileName = "TestMap"
        };
        entities = terrain.Entities;

        Console.WriteLine($"[Terrain] {MapSettings.BiomeOf(spec)} {terrain.SizeChunks} seed {world.Seed}: {terrain.Blocks} blocks, {entities.Count} entities in {started.ElapsedMilliseconds} ms");
        return true;
    }

    private static int FloorDiv(int value, int divisor) =>
        (int)Math.Floor(value / (double)divisor);

    private static int Mod(int value, int modulus) =>
        ((value % modulus) + modulus) % modulus;
}
