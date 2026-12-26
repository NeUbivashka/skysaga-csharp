using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class QuestSupply
{
    private const int CreatureRespawns = 3;

    private readonly Dictionary<(uint Item, uint? Material), float> _amounts = [];

    public float Of(uint item, uint? material)
        => _amounts.Where(entry => entry.Key.Item == item && (material is null || entry.Key.Material == material)).Sum(entry => entry.Value);

    private void Add(uint item, uint? material, float amount)
    {
        material ??= MaterialTable.TryGet(item, out var defaults) && defaults.Length > 0 ? defaults[0] : null;
        _amounts[(item, material)] = _amounts.GetValueOrDefault((item, material)) + amount;
    }

    private void Add(string? table, string biome, uint? entityMaterial, float times)
    {
        if (table is null)
            return;

        foreach (var (drop, amount) in LootTable.Expected(table, biome))
            Add(drop.ItemCrc, drop.Materials.FirstOrDefault() switch
            {
                null => null,
                LootTable.EntityMaterial => entityMaterial,
                var name => Util.ComputeCrc32(name)
            }, amount * times);
    }

    public static QuestSupply Of(IWorldManager world)
    {
        var supply = new QuestSupply();
        var biome = MapSettings.BiomeOf(world.Definition.Spec);
        var voxels = new long[256];

        foreach (var chunk in world.ChunkManager.GetLoadedChunks())
            foreach (var voxel in chunk.GetVoxelData())
                voxels[voxel]++;

        for (var voxel = 0; voxel < WorldChunk.Air; voxel++)
            if (voxels[voxel] > 0 && voxel != TreeGrowth.TreeVoxel && BlockCrcMapping.GetItemCrc(voxel) is { } item)
                supply.Add(item, BlockCrcMapping.GetMaterial(voxel), voxels[voxel]);

        foreach (var group in world.StandingTrees().GroupBy(drop => drop))
            supply.Add(group.Key.LootTable, biome, group.Key.Material, group.Count());

        foreach (var entity in world.EntityManager.Entities)
        {
            if (world.IsOreVein(entity.Id))
                supply.Add(ResourcePickups.VeinTable(entity), "", ResourcePickups.MaterialsOf(entity).FirstOrDefault()
                    ?? (entity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList.FirstOrDefault() : null), 1);
            else if (LootChests.IsLootChest(entity))
                supply.Add(LootChests.TableOf(entity.Name), biome, null, 1);
            else if (entity.TextListParameter("taglist").Contains("aicreature", StringComparer.OrdinalIgnoreCase))
                foreach (var (item, material, amount) in ResourcePickups.CreatureSupply(entity.Name))
                    supply.Add(item, material, amount * CreatureRespawns);
        }

        return supply;
    }
}
