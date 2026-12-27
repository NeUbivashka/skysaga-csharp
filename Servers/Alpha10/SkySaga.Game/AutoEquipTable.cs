using System.Linq;

namespace SkySaga.Game;

public static class AutoEquipTable
{
    private static readonly Lazy<ILookup<string, ushort>> Items = new(Load);

    private static ILookup<string, ushort> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "AutoEquip.txt");
        var lines = File.Exists(path) ? File.ReadLines(path) : [];

        return lines
            .Select(line => line.Split(' '))
            .Where(parts => parts.Length == 2)
            .ToLookup(parts => parts[1], parts => ItemTable.IndexOf(parts[0]));
    }

    public static bool OnFirstCollect(ushort itemIndex) => itemIndex != 0 && Items.Value["Collect"].Contains(itemIndex);

    public static bool OnCraft(ushort itemIndex) => itemIndex != 0 && Items.Value["Craft"].Contains(itemIndex);
}
