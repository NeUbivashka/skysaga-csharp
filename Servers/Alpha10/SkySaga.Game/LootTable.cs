using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public readonly record struct LootBoost(uint ItemCrc, int Count, string?[] Materials, uint? TeachItem);

public readonly record struct LootDrop(uint ItemCrc, int Count, string?[] Materials, uint? TeachItem, LootBoost Boost);

public static class LootTable
{
    private const int MaxDepth = 8;
    private const int MaterialSlots = 4;
    private const float DefaultBoostMultiplier = 2;

    private readonly record struct Biomes(bool Invert, string[] Names)
    {
        public bool Allows(string biome)
            => Names.Length == 0 || Names.Contains(biome, StringComparer.OrdinalIgnoreCase) != Invert;

        public static Biomes Parse(string text)
            => text == "-" ? new(false, []) : new(text.StartsWith('!'), text.TrimStart('!').Split(','));
    }

    private readonly record struct TableEntry(bool IsList, string Name, int Quantity, float Percentage, Biomes Biomes);

    private readonly record struct ListEntry(string Resource, int Quantity, float Frequency, Biomes Biomes, string?[] Materials, uint? TeachItem, LootBoost Boost)
    {
        public LootDrop Drop => new(Util.ComputeCrc32(Resource), Quantity, Materials, TeachItem, Boost);
    }

    public const string EntityMaterial = "@entity";

    private sealed record LootList(bool AddAll, List<ListEntry> Entries);

    private static readonly Lazy<(Dictionary<string, List<TableEntry>> Tables, Dictionary<string, LootList> Lists, HashSet<string> Meats)> Data = new(Load);

    private static (Dictionary<string, List<TableEntry>>, Dictionary<string, LootList>, HashSet<string>) Load()
    {
        var tables = new Dictionary<string, List<TableEntry>>(StringComparer.OrdinalIgnoreCase);
        var lists = new Dictionary<string, LootList>(StringComparer.OrdinalIgnoreCase);
        var meats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "LootTables.txt");

        if (!File.Exists(path))
            return (tables, lists, meats);

        List<TableEntry>? table = null;
        LootList? list = null;
        var multipliers = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            switch (parts)
            {
                case ["boost", var resource, var multiplier]:
                    multipliers[resource] = Parse(multiplier);
                    break;
                case ["table", var name]:
                    tables[name] = table = [];
                    list = null;
                    break;
                case ["list", var name, var mode]:
                    lists[name] = list = new LootList(mode == "all", []);
                    table = null;
                    break;
                case [var kind and ("list" or "table"), var name, var quantity, var percentage, var biomes] when table is not null:
                    table.Add(new TableEntry(kind == "list", name, int.Parse(quantity), Parse(percentage), Biomes.Parse(biomes)));
                    break;
                case ["item", var resource, var quantity, var frequency, var biomes, .. var rest] when list is not null:
                    var count = int.Parse(quantity);
                    var materials = ParseMaterials(rest.Take(MaterialSlots));
                    var options = rest.Skip(MaterialSlots).ToArray();
                    var teachItem = ParseTeachItem(options);
                    var boost = options.SkipWhile(option => option != "boosted").ToArray() is ["boosted", var boostedResource, var boostedQuantity, .. var boostedMaterials]
                        ? new LootBoost(Util.ComputeCrc32(boostedResource), int.Parse(boostedQuantity), ParseMaterials(boostedMaterials.Take(MaterialSlots)), ParseTeachItem(boostedMaterials.Skip(MaterialSlots)))
                        : new LootBoost(Util.ComputeCrc32(resource), (int)(count * multipliers.GetValueOrDefault(resource, DefaultBoostMultiplier)), materials, teachItem);

                    list.Entries.Add(new ListEntry(resource, count, Parse(frequency), Biomes.Parse(biomes), materials, teachItem, boost));
                    break;
                case ["meat", var material]:
                    meats.Add(material);
                    break;
            }
        }

        return (tables, lists, meats);
    }

    private static uint? ParseTeachItem(IEnumerable<string> options) => options.ToArray() is ["teach", var name, ..] ? Util.ComputeCrc32(name) : null;

    private static string?[] ParseMaterials(IEnumerable<string> materials) => [.. materials.Select(material => material == "-" ? null : material)];

    public static uint?[] MaterialCrcs(string?[] materials)
        => [.. materials.Select(material => material is null || material == EntityMaterial ? (uint?)null : Util.ComputeCrc32(material))];

    private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    public static bool Exists(string tableName) => Data.Value.Tables.ContainsKey(tableName);

    public static bool IsMeat(string material) => Data.Value.Meats.Contains(material);

    public static bool IsMeat(uint materialCrc) => Data.Value.Meats.Any(material => Util.ComputeCrc32(material) == materialCrc);

    public static List<LootDrop> Roll(string tableName, string biome)
    {
        var drops = new List<LootDrop>();

        RollTable(tableName, biome, drops, 0);

        return drops;
    }

    public static List<(LootDrop Drop, float Amount)> Expected(string tableName, string biome)
    {
        var expected = new List<(LootDrop, float)>();

        ExpectTable(tableName, biome, 1f, expected, 0);

        return expected;
    }

    private static void ExpectTable(string tableName, string biome, float times, List<(LootDrop, float)> expected, int depth)
    {
        if (depth > MaxDepth || !Data.Value.Tables.TryGetValue(tableName, out var entries))
            return;

        foreach (var entry in entries.Where(entry => entry.Biomes.Allows(biome)))
        {
            var share = times * entry.Quantity * Math.Clamp(entry.Percentage / 100f, 0f, 1f);

            if (!entry.IsList)
            {
                ExpectTable(entry.Name, biome, share, expected, depth + 1);
                continue;
            }

            if (!Data.Value.Lists.TryGetValue(entry.Name, out var list))
                continue;

            var valid = list.Entries.Where(item => item.Biomes.Allows(biome)).ToList();
            var total = valid.Sum(item => item.Frequency);

            foreach (var item in valid)
                expected.Add((item.Drop, share * item.Quantity * (list.AddAll ? 1f : total > 0f ? item.Frequency / total : 0f)));
        }
    }

    private static void RollTable(string tableName, string biome, List<LootDrop> drops, int depth)
    {
        if (depth > MaxDepth || !Data.Value.Tables.TryGetValue(tableName, out var entries))
            return;

        foreach (var entry in entries)
        {
            if (!entry.Biomes.Allows(biome) || Random.Shared.NextSingle() * 100 >= entry.Percentage)
                continue;

            for (var i = 0; i < entry.Quantity; i++)
            {
                if (entry.IsList)
                    RollList(entry.Name, biome, drops);
                else
                    RollTable(entry.Name, biome, drops, depth + 1);
            }
        }
    }

    private static void RollList(string listName, string biome, List<LootDrop> drops)
    {
        if (!Data.Value.Lists.TryGetValue(listName, out var list))
            return;

        var valid = list.Entries.Where(entry => entry.Biomes.Allows(biome)).ToList();

        if (list.AddAll)
        {
            drops.AddRange(valid.Select(entry => entry.Drop));
            return;
        }

        var total = valid.Sum(entry => entry.Frequency);
        var roll = Random.Shared.NextSingle() * total;

        foreach (var entry in valid)
        {
            roll -= entry.Frequency;

            if (roll < 0)
            {
                drops.Add(entry.Drop);
                return;
            }
        }
    }
}
