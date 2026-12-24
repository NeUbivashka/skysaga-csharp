using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public readonly record struct ItemValue(int Value, bool IsSellable);

public static class ItemValueTable
{
    private static readonly Lazy<Dictionary<uint, ItemValue>> ByCrc = new(Load);

    private static Dictionary<uint, ItemValue> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ItemValues.txt");

        if (!File.Exists(path))
        {
            Console.WriteLine($"[ItemValueTable] {path} is missing: items have no value.");
            return [];
        }

        return File.ReadLines(path)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 3)
            .ToDictionary(parts => Util.ComputeCrc32(parts[0]), parts => new ItemValue(int.Parse(parts[1], CultureInfo.InvariantCulture), parts[2] == "1"));
    }

    public static bool TryGet(uint itemCrc, out ItemValue value) => ByCrc.Value.TryGetValue(itemCrc, out value);
}
