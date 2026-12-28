using System.Linq;
using System.Text.Json;

namespace SkySaga.Game;

public sealed record AdventureChest(string Entity, string Quest);

public sealed record AdventureLandmark(
    string Name,
    string Kind,
    string? Parent,
    string Style,
    List<AdventureChest> Chests,
    List<string> Npcs,
    List<string> Creatures,
    List<string> Bosses,
    List<string> Props,
    int Guards)
{
    public List<string> Devices { get; init; } = [];
}

public sealed record AdventurePlan(string Quest, List<string> Steps, List<AdventureLandmark> Landmarks);

public static class AdventureQuestTable
{
    private sealed record Tables(
        List<string> SharedLandmarks,
        Dictionary<string, string> EntranceNames,
        Dictionary<string, int> CompletionXp,
        List<string> Challenges,
        List<string> QuestItems,
        Dictionary<string, AdventurePlan> Adventures);

    private static readonly Lazy<Tables> Data = new(Load);
    private static readonly Lazy<HashSet<string>> Quests = new(() => new(Data.Value.Challenges, StringComparer.OrdinalIgnoreCase));
    private static readonly Lazy<HashSet<uint>> Items = new(() => [.. Data.Value.QuestItems.Select(name => Util.ComputeCrc32(name))]);

    private static Tables Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "AdventureQuests.json");

        return File.Exists(path) ? JsonSerializer.Deserialize<Tables>(File.ReadAllText(path))! : new Tables([], [], [], [], [], []);
    }

    public static uint SharedLandmarkCount => (uint)Data.Value.SharedLandmarks.Count;

    public static uint SharedLandmarkIndex(string name) => (uint)(Data.Value.SharedLandmarks.IndexOf(name) + 1);

    public static string DisplayedAs(string landmark) => Data.Value.EntranceNames.GetValueOrDefault(landmark, landmark);

    public static int CompletionXp(string biome) => Data.Value.CompletionXp.GetValueOrDefault(biome);

    public static bool IsMainQuest(string challenge) => Quests.Value.Contains(challenge);

    public static bool IsAdventureQuest(string challenge) => IsMainQuest(challenge) || QuestVendorTable.IsVendorQuest(challenge);

    public static bool IsQuestItem(uint itemCrc) => Items.Value.Contains(itemCrc) || QuestVendorTable.IsQuestItem(itemCrc);

    private const string BossName = "_BOSS_";

    private static readonly Lazy<HashSet<string>> Bosses = new(() => new(Data.Value.Adventures.Values
        .SelectMany(plan => plan.Landmarks).SelectMany(landmark => landmark.Bosses), StringComparer.OrdinalIgnoreCase));

    public static bool IsMissingBoss(string entity) => entity.Contains(BossName, StringComparison.OrdinalIgnoreCase) && !Bosses.Value.Contains(entity);

    public static AdventurePlan? PlanOf(string? adventure) => adventure is null ? null : Data.Value.Adventures.GetValueOrDefault(adventure);
}
