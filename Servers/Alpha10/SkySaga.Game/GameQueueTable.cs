using System.Linq;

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
    bool Playable)
{
    public uint Crc { get; } = Util.ComputeCrc32(Name);
}

public static class GameQueueTable
{
    public const string BuildOff = "BuildOff";

    private static readonly Lazy<GameQueueInfo[]> Loaded = new(() => JsonSerializer.Deserialize<GameQueueInfo[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "GameQueues.json")))!);

    public static IReadOnlyList<GameQueueInfo> All => Loaded.Value;

    public static GameQueueInfo? Find(uint crc) => All.FirstOrDefault(queue => queue.Crc == crc);
}
