using System.Linq;

namespace SkySaga.Game;

public sealed record BlueprintStudioItem(string Item, string?[] Materials);

public sealed record BlueprintRulesData(
    int MaximumStudios,
    double CommissionMultiplier,
    double RetailBase,
    double RetailPropMultiplier,
    double RetailSizeMultiplier,
    double RetailVoxelMultiplier,
    int MaximumPropCount,
    int MaximumRetailCost,
    int MinimumPropCount,
    int MinimumVoxelCount,
    double PurchaseMarkup,
    double SoftToHardCurrency,
    string StudioItem,
    string StudioMapSpec,
    string ProjectorItem,
    string ProjectorArea,
    double CraftingSeconds,
    List<string> KeepItems,
    List<BlueprintStudioItem> AddItems,
    List<string> Tags);

public static class BlueprintRules
{
    private const double SubmissionMultiplier = 0.01;

    private static readonly Lazy<BlueprintRulesData> Loaded = new(() => JsonSerializer.Deserialize<BlueprintRulesData>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "BlueprintRules.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!);

    private static readonly Lazy<HashSet<uint>> Kept = new(() => [.. Data.KeepItems.Select(name => Util.ComputeCrc32(name))]);

    private static readonly Lazy<HashSet<uint>> KnownTags = new(() => [.. Data.Tags.Select(name => Util.ComputeCrc32(name))]);

    public static BlueprintRulesData Data => Loaded.Value;

    public static bool IsKept(uint itemCrc) => Kept.Value.Contains(itemCrc);

    public static bool IsTag(uint tag) => KnownTags.Value.Contains(tag);

    public static int RetailCost(long voxelValue, long propValue, long volume)
        => (int)Math.Min(int.MaxValue, Math.Round(Data.RetailBase + Data.RetailVoxelMultiplier * voxelValue + Data.RetailPropMultiplier * propValue + Data.RetailSizeMultiplier * volume));

    public static int SubmissionCost(int retail) => (int)Math.Round(retail * SubmissionMultiplier);

    public static int HardCurrencyPrice(long knots) => (int)Math.Round(knots * Data.SoftToHardCurrency, MidpointRounding.AwayFromZero);

    public static long PurchasePrice(uint itemCrc, int count)
        => ItemValueTable.TryGet(itemCrc, out var value) ? (long)Math.Round(value.Value * Data.PurchaseMarkup) * count : 0;

    public static int Commission(int retail) => (int)Math.Round(retail * Data.CommissionMultiplier);
}
