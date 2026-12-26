using System.Collections.Concurrent;

namespace SkySaga.Data;

public static class PlayerSigils
{
    public const uint Default = 1;

    private static readonly uint[] NewPlayers = [Default, 16];
    private static readonly ConcurrentDictionary<string, Dictionary<string, uint>> Awards = new();

    public static IReadOnlyList<(uint Index, uint Rank)> Owned(string dataDirectory, IEnumerable<string>? completedChallenges)
    {
        var awards = Awards.GetOrAdd(dataDirectory, Load);

        return [.. NewPlayers.Select(index => (index, 0u)),
            .. (completedChallenges ?? []).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(awards.ContainsKey)
                .GroupBy(name => awards[name])
                .Select(group => (group.Key, (uint)group.Count()))
                .OrderBy(entry => entry.Key)];
    }

    public static uint Current(int? saved, IEnumerable<(uint Index, uint Rank)> owned)
        => saved is { } sigil && owned.Any(entry => entry.Index == (uint)sigil) ? (uint)sigil : Default;

    private static Dictionary<string, uint> Load(string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "SigilAwards.txt");

        return File.Exists(path)
            ? File.ReadLines(path)
                .Select(line => line.Split(' ', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[1].Trim(), parts => uint.Parse(parts[0]), StringComparer.OrdinalIgnoreCase)
            : [];
    }
}
