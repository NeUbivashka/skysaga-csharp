using System.Linq;
using SkySaga.Game.Managers.World;

namespace SkySaga.Game;

public sealed record TeamBase(int[] Min, int[] Max, float Yaw, int[][] Spawns)
{
    public bool Contains(Vector3 position)
        => position.X >= Min[0] && position.X < Max[0] && position.Y >= Min[1] && position.Y < Max[1] && position.Z >= Min[2] && position.Z < Max[2];

    public Vector3 SpawnPoint(int index)
    {
        var voxel = Spawns[index % Spawns.Length];

        return new Vector3(voxel[0] + 0.5f, voxel[1], voxel[2] + 0.5f);
    }
}

public sealed record FlagSpot(int[] Voxel, float Yaw)
{
    public Vector3 Position => new(Voxel[0] + 0.5f, Voxel[1], Voxel[2] + 0.5f);
}

public sealed record FlagRules(int ZoneSize, double ReturnFromGroundSeconds, double ReturnAfterCaptureSeconds, uint ThrowActionList, FlagSpot[] Spots);

public sealed record TeamGameInfo(
    string Entity,
    int MinimumPlayers,
    int RoundSeconds,
    int RoundScore,
    int RoundsToWin,
    int MaximumRounds,
    double KillAssistSeconds,
    double KnockOffSeconds,
    Dictionary<string, double> Phases,
    Dictionary<string, int> LimitItems,
    TeamBase[] Teams,
    FlagRules? Flags = null)
{
    private readonly Dictionary<uint, int> _limits = LimitItems.ToDictionary(entry => Util.ComputeCrc32(entry.Key), entry => entry.Value);

    public int ItemLimit(uint itemCrc) => _limits.GetValueOrDefault(itemCrc, int.MaxValue);
}

public static class TeamGameRules
{
    private static readonly Lazy<Dictionary<string, TeamGameInfo>> Loaded = new(() => JsonSerializer.Deserialize<Dictionary<string, TeamGameInfo>>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "TeamGames.json")))!);

    public static TeamGameInfo For(GameMode mode) => Loaded.Value[mode.ToString()];
}
