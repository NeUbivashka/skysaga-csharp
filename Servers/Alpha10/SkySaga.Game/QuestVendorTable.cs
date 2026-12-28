using System.Linq;
using System.Text.Json;

namespace SkySaga.Game;

public sealed record QuestVendorCamp(string Landmark, string Style);

public sealed record QuestVendor(
    string Name,
    string Entity,
    string? Adventure,
    Dictionary<string, int> Counts,
    bool StartsByItself,
    List<string> Quests,
    List<QuestVendorCamp> Camps,
    List<string> Devices);

public static class QuestVendorTable
{
    private const string DefaultSize = "Large";

    private sealed record Tables(
        List<QuestVendor> Vendors,
        List<string> Challenges,
        Dictionary<string, List<string>> QuestBiomes,
        List<string> QuestItems,
        Dictionary<string, string> MapSizes,
        Dictionary<string, List<string>> EmoteTags,
        Dictionary<string, List<string>> MaterialCategories,
        Dictionary<string, Dictionary<string, List<string>>> Palettes);

    private static readonly Lazy<Tables> Data = new(Load);
    private static readonly Lazy<HashSet<string>> Quests = new(() => new(Data.Value.Challenges, StringComparer.OrdinalIgnoreCase));
    private static readonly Lazy<HashSet<uint>> Items = new(() => [.. Data.Value.QuestItems.Select(name => Util.ComputeCrc32(name))]);

    private static Tables Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "QuestVendors.json");

        return File.Exists(path) ? JsonSerializer.Deserialize<Tables>(File.ReadAllText(path))! : new Tables([], [], [], [], [], [], [], []);
    }

    public static IReadOnlyList<QuestVendor> Vendors => Data.Value.Vendors;

    public static QuestVendor? Of(string entity, string? adventure)
        => Data.Value.Vendors.Where(vendor => vendor.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase)
                && (vendor.Adventure is null || vendor.Adventure.Equals(adventure, StringComparison.OrdinalIgnoreCase)))
            .MaxBy(vendor => vendor.Adventure is not null);

    public static bool IsVendorQuest(string challenge) => Quests.Value.Contains(challenge);

    public static bool IsQuestItem(uint itemCrc) => Items.Value.Contains(itemCrc);

    public static bool IsForBiome(string challenge, string biome)
        => !Data.Value.QuestBiomes.TryGetValue(challenge, out var biomes) || biomes.Contains(biome);

    public static int CountFor(QuestVendor vendor, string mapSize)
        => vendor.Counts.GetValueOrDefault(Data.Value.MapSizes.GetValueOrDefault(mapSize) ?? DefaultSize);

    public static bool HasTag(string emote, string tag)
        => tag.Length == 0 || Data.Value.EmoteTags.TryGetValue(emote, out var tags) && tags.Contains(tag);

    public static string? RealmMaterial(string palette, string resource, int slot, int tier)
        => Data.Value.MaterialCategories.TryGetValue(resource, out var categories) && slot < categories.Count
            && Data.Value.Palettes.TryGetValue(palette, out var materials)
            && materials.TryGetValue(categories[slot], out var tiers) && tier >= 1 && tier <= tiers.Count && tiers[tier - 1].Length > 0
                ? tiers[tier - 1] : null;
}
