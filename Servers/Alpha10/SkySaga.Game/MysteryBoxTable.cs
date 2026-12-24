using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public enum MysteryBoxRarity
{
    Unknown,
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

public record MysteryBoxInfo(string Item, string LootTable, MysteryBoxRarity Rarity, int TotalValue);

public static class MysteryBoxTable
{
    private static readonly Lazy<Dictionary<uint, MysteryBoxInfo>> Boxes = new(Load);

    private static Dictionary<uint, MysteryBoxInfo> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "MysteryBoxes.txt");

        return File.Exists(path)
            ? File.ReadLines(path).Select(line => line.Split(' ')).Where(parts => parts.Length == 4)
                .ToDictionary(parts => Util.ComputeCrc32(parts[0]),
                    parts => new MysteryBoxInfo(parts[0], parts[1], Enum.Parse<MysteryBoxRarity>(parts[2]), int.Parse(parts[3], CultureInfo.InvariantCulture)))
            : [];
    }

    public static bool TryGet(uint itemCrc, [NotNullWhen(true)] out MysteryBoxInfo? box) => Boxes.Value.TryGetValue(itemCrc, out box);
}
