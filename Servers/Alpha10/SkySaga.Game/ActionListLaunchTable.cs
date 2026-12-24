using System.Linq;

namespace SkySaga.Game;

public readonly record struct ListLaunch(string EquippedAction, uint Resource, bool ConsumesResource, HashSet<uint> Launchers);

public static class ActionListLaunchTable
{
    private static readonly Lazy<Dictionary<uint, ListLaunch>> LaunchesByList = new(Load);

    private static Dictionary<uint, ListLaunch> Load()
    {
        var map = new Dictionary<uint, ListLaunch>();
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ActionListLaunches.txt");

        if (!File.Exists(path))
            return map;

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length != 5 || !uint.TryParse(parts[0], out var listId))
                continue;

            map[listId] = new ListLaunch(parts[1], Util.ComputeCrc32(parts[2]), parts[3] == "1", [.. parts[4].Split(',').Select(name => Util.ComputeCrc32(name))]);
        }

        return map;
    }

    public static bool TryGet(uint listId, out ListLaunch launch) => LaunchesByList.Value.TryGetValue(listId, out launch);
}
