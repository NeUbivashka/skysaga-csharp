using System.Linq;

namespace SkySaga.Game;

public static class ActionListLearnTable
{
    private static readonly Lazy<Dictionary<uint, string>> Categories = new(Load);

    private static Dictionary<uint, string> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ActionListLearn.txt");

        return File.Exists(path)
            ? File.ReadLines(path).Select(line => line.Split(' ')).Where(parts => parts.Length == 2).ToDictionary(parts => uint.Parse(parts[0]), parts => parts[1])
            : [];
    }

    public static bool TryGet(uint listId, [NotNullWhen(true)] out string? category) => Categories.Value.TryGetValue(listId, out category);
}
