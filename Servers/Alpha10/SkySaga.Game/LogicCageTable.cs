using System.Linq;

namespace SkySaga.Game;

public static class LogicCageTable
{
    private static readonly Lazy<Dictionary<string, string>> Creatures = new(() =>
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "LogicCages.txt");

        return File.Exists(path)
            ? File.ReadLines(path)
                .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    });

    public static bool TryGet(string cage, out string creature) => Creatures.Value.TryGetValue(cage, out creature!);
}
