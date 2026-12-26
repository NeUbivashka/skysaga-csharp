using System.Collections.Concurrent;

namespace SkySaga.Data;

public static class PlayerSigils
{
    public const uint Default = 1;

    private static readonly uint[] NewPlayers = [Default, 16];
    private static readonly ConcurrentDictionary<string, Dictionary<string, uint>> Awards = new();
    private static readonly ConcurrentDictionary<string, Dictionary<string, uint>> Names = new();
    private static readonly ConcurrentDictionary<string, Dictionary<string, uint>> Values = new();

    public static IReadOnlyList<(uint Index, uint Rank)> Owned(string dataDirectory, IEnumerable<string>? completedChallenges, IEnumerable<string>? learned)
    {
        var awards = Awards.GetOrAdd(dataDirectory, directory => Load(directory, "SigilAwards.txt"));
        List<(uint Index, uint Rank)> awarded = [.. (completedChallenges ?? []).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(awards.ContainsKey)
            .GroupBy(name => awards[name])
            .Select(group => (group.Key, (uint)group.Count()))];

        return [.. NewPlayers.Select(index => (index, 0u)),
            .. awarded.Concat((learned ?? []).Select(name => IndexOf(dataDirectory, name)).OfType<uint>()
                    .Except([.. awarded.Select(entry => entry.Index), .. NewPlayers])
                    .Select(index => (Index: index, Rank: 1u)))
                .OrderBy(entry => entry.Index)];
    }

    public static uint? IndexOf(string dataDirectory, string name)
        => Names.GetOrAdd(dataDirectory, directory => Load(directory, "Sigils.txt")).TryGetValue(name, out var index) ? index : null;

    public static uint? ValueOf(string dataDirectory, string name)
        => Values.GetOrAdd(dataDirectory, directory => Load(directory, "SigilValues.txt")).TryGetValue(name, out var value) ? value : null;

    public static string? NameOf(string dataDirectory, Func<string, bool> matches)
        => Names.GetOrAdd(dataDirectory, directory => Load(directory, "Sigils.txt")).Keys.FirstOrDefault(matches);

    public static uint Current(int? saved, IEnumerable<(uint Index, uint Rank)> owned)
        => saved is { } sigil && owned.Any(entry => entry.Index == (uint)sigil) ? (uint)sigil : Default;

    private static Dictionary<string, uint> Load(string dataDirectory, string fileName)
    {
        var path = Path.Combine(dataDirectory, fileName);

        return File.Exists(path)
            ? File.ReadLines(path)
                .Select(line => line.Split(' ', 2))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[1].Trim(), parts => uint.Parse(parts[0]), StringComparer.OrdinalIgnoreCase)
            : [];
    }
}
