using System.Linq;
using SkySaga.Data.Entities;

namespace SkySaga.Game;

public sealed record GameQueueInfo(
    string Name,
    int Minimum,
    int Recommended,
    int Maximum,
    double MinimumWaitSeconds,
    double RecommendedWaitSeconds,
    double InviteSeconds,
    double GraceSeconds,
    bool GroupPlay,
    int MinimumGroup,
    bool Playable,
    string? Condition = null)
{
    public uint Crc { get; } = Util.ComputeCrc32(Name);
}

public static class GameQueueTable
{
    public const string BuildOff = "BuildOff";

    public const string TeamDeathmatch = "TDM";

    public const string CaptureTheFlag = "CTF";

    public static WorldKind WorldKindOf(GameQueueInfo queue) => queue.Name switch
    {
        BuildOff => WorldKind.BuildOff,
        TeamDeathmatch => WorldKind.TeamDeathmatch,
        CaptureTheFlag => WorldKind.CaptureTheFlag,
        _ when EndGameTable.ForQueue(queue.Name) is not null => WorldKind.EndGame,
        _ => throw new NotSupportedException($"{queue.Name} has no matches yet.")
    };

    private static readonly Lazy<GameQueueInfo[]> Loaded = new(() => JsonSerializer.Deserialize<GameQueueInfo[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "GameQueues.json")))!);

    public static IReadOnlyList<GameQueueInfo> All => Loaded.Value;

    public static GameQueueInfo? Find(uint crc) => All.FirstOrDefault(queue => queue.Crc == crc);
}
