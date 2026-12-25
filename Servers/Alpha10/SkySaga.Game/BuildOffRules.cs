using System.Linq;

namespace SkySaga.Game;

public sealed record BuildOffTopic(string Name, string RewardSet);

public sealed record BuildOffPrize(string LootTable, uint Xp);

public sealed record BuildOffRewardSet(string Consolation, BuildOffPrize[] Places);

public sealed record BuildOffPlot(int[] Spawn, int[] Visitor, int[] Min, int[] Max)
{
    public Vector3 SpawnPoint => Standing(Spawn);

    public Vector3 VisitorPoint => Standing(Visitor);

    public bool Contains(Vector3Int voxel)
        => voxel.X >= Min[0] && voxel.X < Max[0] && voxel.Y >= Min[1] && voxel.Y < Max[1] && voxel.Z >= Min[2] && voxel.Z < Max[2];

    private static Vector3 Standing(int[] voxel) => new(voxel[0] + 0.5f, voxel[1], voxel[2] + 0.5f);
}

public sealed record BuildOffRulesData(
    Dictionary<string, double> Stages,
    int MinimumPlayers,
    double CraftingSeconds,
    string[] KeepItems,
    BuildOffTopic[] Topics,
    Dictionary<string, BuildOffRewardSet> RewardSets,
    BuildOffPlot[] Plots);

public static class BuildOffRules
{
    private static readonly Lazy<BuildOffRulesData> Loaded = new(() => JsonSerializer.Deserialize<BuildOffRulesData>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "BuildOff.json")))!);

    private static readonly Lazy<HashSet<uint>> Kept = new(() => [.. Data.KeepItems.Select(name => Util.ComputeCrc32(name))]);

    public static BuildOffRulesData Data => Loaded.Value;

    public static bool IsKept(uint itemCrc) => Kept.Value.Contains(itemCrc);

    public static TimeSpan Duration(BuildOffStage stage) => TimeSpan.FromSeconds(Data.Stages[stage.ToString()]);
}
