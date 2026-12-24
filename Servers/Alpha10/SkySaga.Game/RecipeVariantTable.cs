using System.Linq;

namespace SkySaga.Game;

public readonly record struct RecipeVariantInfo(ushort WireIndex, string Name, string Tier)
{
    public bool IsRandom => Tier == "*";
}

public static class RecipeVariantTable
{
    private static readonly Lazy<(List<RecipeVariantInfo> List, Dictionary<uint, RecipeVariantInfo> ByCrc)> Data = new(Load);

    private static (List<RecipeVariantInfo>, Dictionary<uint, RecipeVariantInfo>) Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "RecipeVariants.txt");
        List<RecipeVariantInfo> list = File.Exists(path)
            ? [.. File.ReadLines(path).Select(line => line.Split(' ')).Where(parts => parts.Length == 2)
                .Select((parts, index) => new RecipeVariantInfo((ushort)(index + 1), parts[0], parts[1]))]
            : [];

        return (list, list.ToDictionary(variant => Util.ComputeCrc32(variant.Name)));
    }

    public static bool TryGet(uint nameCrc, out RecipeVariantInfo variant) => Data.Value.ByCrc.TryGetValue(nameCrc, out variant);

    public static string? NameOf(ushort wireIndex)
        => wireIndex >= 1 && wireIndex <= Data.Value.List.Count ? Data.Value.List[wireIndex - 1].Name : null;

    public static uint? Resolve(uint? nameCrc)
    {
        if (nameCrc is not { } crc || !TryGet(crc, out var variant) || !variant.IsRandom || !RecipeTable.TryGetByVariant(variant.WireIndex, out var recipe))
            return nameCrc;

        var tiers = recipe.Variants.Select(index => Data.Value.List[index - 1]).Where(other => !other.IsRandom).GroupBy(other => other.Tier).ToList();

        if (tiers.Count == 0)
            return nameCrc;

        var choices = tiers[Random.Shared.Next(tiers.Count)].ToList();

        return Util.ComputeCrc32(choices[Random.Shared.Next(choices.Count)].Name);
    }
}
