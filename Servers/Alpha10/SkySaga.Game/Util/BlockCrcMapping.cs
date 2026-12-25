namespace SkySaga.Game;

public static class BlockCrcMapping
{
    private sealed record Voxel(uint Item, uint? Material);

    private sealed record Maps(Dictionary<int, Voxel> ByVoxel, Dictionary<uint, int> ByItem, Dictionary<(uint Item, uint Material), int> ByMaterial);

    private static readonly Lazy<Maps> Tables = new(Load);

    private static Maps Load()
    {
        var maps = new Maps([], [], []);
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "VoxelLoot.txt");

        if (!File.Exists(path))
            return maps;

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length < 4 || !int.TryParse(parts[0], out var voxel))
                continue;

            var (item, name) = (parts[1], parts[2]);
            var itemCrc = Util.ComputeCrc32(item);
            uint? material = parts[3] == "-" ? null : Util.ComputeCrc32(parts[3]);

            maps.ByVoxel[voxel] = new Voxel(itemCrc, material);

            if (item == name)
                maps.ByItem[itemCrc] = voxel;
            else
                maps.ByItem.TryAdd(itemCrc, voxel);

            if (material is not { } colour)
                continue;

            if (name.StartsWith(item + "_", StringComparison.Ordinal))
                maps.ByMaterial[(itemCrc, colour)] = voxel;
            else
                maps.ByMaterial.TryAdd((itemCrc, colour), voxel);
        }

        return maps;
    }

    public static uint? GetItemCrc(int blockId)
        => Tables.Value.ByVoxel.TryGetValue(blockId, out var voxel) ? voxel.Item : null;

    public static uint? GetMaterial(int blockId)
        => Tables.Value.ByVoxel.TryGetValue(blockId, out var voxel) ? voxel.Material : null;

    public static int? GetBlockId(uint itemCrc, uint? material = null)
        => material is { } colour && Tables.Value.ByMaterial.TryGetValue((itemCrc, colour), out var coloured) ? coloured
            : Tables.Value.ByItem.TryGetValue(itemCrc, out var blockId) ? blockId : null;

    public static int? GetBlockId(uint itemCrc, IReadOnlyList<uint?> materials)
        => GetBlockId(itemCrc, materials.Count > 0 ? materials[0] : null);
}
