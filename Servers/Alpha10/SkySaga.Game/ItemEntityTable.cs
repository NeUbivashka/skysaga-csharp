using System.Linq;

namespace SkySaga.Game;

public record ItemEntityInfo(string EntityType, uint? TeachItemCrc);

public static class ItemEntityTable
{
    private static readonly Lazy<Dictionary<uint, ItemEntityInfo>> Items = new(Load);

    private static Dictionary<uint, ItemEntityInfo> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ItemEntities.txt");

        return File.Exists(path)
            ? File.ReadLines(path).Select(line => line.Split(' ')).Where(parts => parts.Length == 3)
                .ToDictionary(parts => Util.ComputeCrc32(parts[0]), parts => new ItemEntityInfo(parts[1], parts[2] == "-" ? null : Util.ComputeCrc32(parts[2])))
            : [];
    }

    public static bool TryGet(uint itemCrc, [NotNullWhen(true)] out ItemEntityInfo? info) => Items.Value.TryGetValue(itemCrc, out info);
}
