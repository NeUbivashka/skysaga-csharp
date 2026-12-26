using System.Linq;

namespace SkySaga.Game;

public sealed record DungeonSquad(double Weight, List<string> Members);

public sealed record DungeonSpawner(string Params, int[] At, string? Crystal, List<DungeonSquad> Squads);

public sealed record DungeonSpawnRule(int Total, int AtOnce, float[] Delay, bool AfterAllDead, float PlayerRange, float Scatter);

public record DungeonArea(int[] Min, int[] Max)
{
    public bool Contains(Vector3 point)
        => point.X >= Min[0] && point.X < Max[0] && point.Y >= Min[1] && point.Y < Max[1] && point.Z >= Min[2] && point.Z < Max[2];
}

public sealed record DungeonRoom(string Name, int[] Min, int[] Max, List<DungeonSpawner> Spawners) : DungeonArea(Min, Max);

public sealed record DungeonInfo(
    string Queue,
    string Template,
    string MapSpec,
    string Quest,
    Guid Board,
    string Display,
    int[] Start,
    List<int[]> Doors,
    List<DungeonRoom> Rooms,
    DungeonArea Finish);

public static class EndGameTable
{
    private sealed record Tables(int MinimumPlayers, double CraftingSeconds, Dictionary<string, double> Phases, Dictionary<string, DungeonSpawnRule> SpawnParams, List<DungeonInfo> Dungeons);

    private static readonly Lazy<Tables> Data = new(() => JsonSerializer.Deserialize<Tables>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "EndGame.json")))!);

    public static int MinimumPlayers => Data.Value.MinimumPlayers;

    public static double CraftingSeconds => Data.Value.CraftingSeconds;

    public static double SecondsOf(EndGameState state) => Data.Value.Phases[state.ToString()];

    public static DungeonSpawnRule RuleOf(DungeonSpawner spawner) => Data.Value.SpawnParams[spawner.Params];

    public static DungeonInfo? ForQueue(string queue) => Data.Value.Dungeons.Find(dungeon => dungeon.Queue == queue);

    public static DungeonInfo? ForTemplate(string template) => Data.Value.Dungeons.Find(dungeon => dungeon.Template == template);

    public static bool IsObjective(string challenge) => Data.Value.Dungeons.Any(dungeon => dungeon.Quest.Equals(challenge, StringComparison.OrdinalIgnoreCase));
}
