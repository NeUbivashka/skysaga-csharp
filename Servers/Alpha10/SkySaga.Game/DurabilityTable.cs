namespace SkySaga.Game;

public static class DurabilityTable
{
    private static readonly Lazy<Dictionary<uint, (uint Max, uint Base)>> ByCrc = new(Load);

    private static Dictionary<uint, (uint Max, uint Base)> Load()
    {
        var map = new Dictionary<uint, (uint Max, uint Base)>();
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Durability.txt");

        if (!File.Exists(path))
            return map;

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 3 && uint.TryParse(parts[1], out var max) && uint.TryParse(parts[2], out var baseValue))
                map.TryAdd(Util.ComputeCrc32(parts[0]), (max, baseValue));
        }

        return map;
    }

    public static bool TryGetMax(uint nameCrc, out uint max)
    {
        var found = ByCrc.Value.TryGetValue(nameCrc, out var entry);
        max = entry.Max;
        return found;
    }

    public static float QualityOf(uint nameCrc)
        => ByCrc.Value.TryGetValue(nameCrc, out var entry) && entry.Base > 0 ? entry.Max / (float)entry.Base : 1f;
}
