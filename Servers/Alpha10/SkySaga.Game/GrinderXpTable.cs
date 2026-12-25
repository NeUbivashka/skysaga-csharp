using System.Linq;
using System.Globalization;

namespace SkySaga.Game;

public static class GrinderXpTable
{
    private static readonly string[] Difficulties = ["Easy", "Medium", "Hard"];

    private static readonly Lazy<Dictionary<(string Kind, string Name), float[]>> Rows = new(Load);

    private static readonly Lazy<Dictionary<uint, int>> Harvest = new(()
        => Rows.Value.Where(row => row.Key.Kind == "harvest").ToDictionary(row => Util.ComputeCrc32(row.Key.Name), row => (int)row.Value[0]));

    private static Dictionary<(string Kind, string Name), float[]> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "GrinderXp.txt");

        if (!File.Exists(path))
            return [];

        return File.ReadLines(path)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 3)
            .ToDictionary(parts => (parts[0], parts[1]), parts => parts.Skip(2).Select(value => float.Parse(value, CultureInfo.InvariantCulture)).ToArray());
    }

    public static int ForHarvesting(uint itemCrc) => Harvest.Value.GetValueOrDefault(itemCrc);

    public static float RankMultiplier(string job, int rank)
        => Rows.Value.TryGetValue(("rank", job), out var values) ? values[Math.Clamp(rank - 1, 0, values.Length - 1)] : 1f;

    public static float DifficultyMultiplier(string? adventure, string difficulty)
        => adventure is not null && Rows.Value.TryGetValue(("difficulty", adventure), out var values) && Array.IndexOf(Difficulties, difficulty) is var index and >= 0
            ? values[index] : 1f;
}
