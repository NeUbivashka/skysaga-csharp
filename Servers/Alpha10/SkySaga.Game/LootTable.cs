using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public readonly record struct LootBoost(uint ItemCrc, int Count, string?[] Materials, uint? TeachItem);

public readonly record struct LootDrop(uint ItemCrc, int Count, string?[] Materials, uint? TeachItem, LootBoost Boost, uint[]? Perks = null);

public readonly record struct LootPlace(string Biome, string? Adventure = null, string? Difficulty = null, string? WorldType = null)
{
    public static implicit operator LootPlace(string biome) => new(biome);
}

public static class LootTable
{
    private const int MaxDepth = 8;
    private const int MaterialSlots = 4;
    private const float DefaultBoostMultiplier = 2;

    private readonly record struct Names(bool Invert, string[] Values)
    {
        public bool Allows(string? name)
            => Values is null || name is null || Values.Contains(name, StringComparer.OrdinalIgnoreCase) != Invert;

        public static Names Parse(string text) => new(text.StartsWith('!'), text.TrimStart('!').Split(','));
    }

    private readonly record struct Places(Names Biomes, Names Adventures, Names Difficulties, Names WorldTypes)
    {
        public bool Allows(LootPlace place)
            => Biomes.Allows(place.Biome) && Adventures.Allows(place.Adventure) && Difficulties.Allows(place.Difficulty) && WorldTypes.Allows(place.WorldType);

        public static Places Parse(string text)
        {
            var places = new Places();

            foreach (var part in text == "-" ? [] : text.Split(';'))
                places = part.Split('=') switch
                {
                    ["biome", var names] => places with { Biomes = Names.Parse(names) },
                    ["adventure", var names] => places with { Adventures = Names.Parse(names) },
                    ["difficulty", var names] => places with { Difficulties = Names.Parse(names) },
                    ["world", var names] => places with { WorldTypes = Names.Parse(names) },
                    _ => throw new InvalidDataException($"Unknown loot filter '{part}'.")
                };

            return places;
        }
    }

    private readonly record struct TableEntry(bool IsList, string Name, int Quantity, float Percentage, Places Places);

    private readonly record struct ListEntry(string Resource, int Quantity, float Frequency, Places Places, string?[] Materials, uint? TeachItem, LootBoost Boost, uint[] Perks)
    {
        public LootDrop Drop => new(Util.ComputeCrc32(Resource), Quantity, Materials, TeachItem, Boost,
            Perks.Length > 0 ? [.. ItemPerks.Roll(Util.ComputeCrc32(Resource)), .. Perks] : null);
    }

    public const string EntityMaterial = "@entity";

    private sealed record LootList(bool AddAll, List<ListEntry> Entries);

    private static readonly Lazy<(Dictionary<string, List<TableEntry>> Tables, Dictionary<string, LootList> Lists, HashSet<string> Meats, Dictionary<string, (string Table, int Total)> HitLoot)> Data = new(Load);

    private static (Dictionary<string, List<TableEntry>>, Dictionary<string, LootList>, HashSet<string>, Dictionary<string, (string, int)>) Load()
    {
        var tables = new Dictionary<string, List<TableEntry>>(StringComparer.OrdinalIgnoreCase);
        var lists = new Dictionary<string, LootList>(StringComparer.OrdinalIgnoreCase);
        var meats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hitLoot = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "LootTables.txt");

        if (!File.Exists(path))
            return (tables, lists, meats, hitLoot);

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
                case ["hitloot", var token, var hitTable, var total]:
                    hitLoot[token] = (hitTable, int.Parse(total));
                    break;
                case ["table", var name]:
                    tables[name] = table = [];
                    list = null;
                    break;
                case ["list", var name, var mode]:
                    lists[name] = list = new LootList(mode == "all", []);
                    table = null;
                    break;
                case [var kind and ("list" or "table"), var name, var quantity, var percentage, var places] when table is not null:
                    table.Add(new TableEntry(kind == "list", name, int.Parse(quantity), Parse(percentage), Places.Parse(places)));
                    break;
                case ["item", var resource, var quantity, var frequency, var places, .. var rest] when list is not null:
                    var count = int.Parse(quantity);
                    var materials = ParseMaterials(rest.Take(MaterialSlots));
                    var options = rest.Skip(MaterialSlots).ToArray();
                    uint[] perks = [];

                    if (options is ["perks", var names, ..])
                    {
                        perks = [.. names.Split(',').Select(perk => Util.ComputeCrc32(perk))];
                        options = options[2..];
                    }

                    var teachItem = ParseTeachItem(options);
                    var boost = options.SkipWhile(option => option != "boosted").ToArray() is ["boosted", var boostedResource, var boostedQuantity, .. var boostedMaterials]
                        ? new LootBoost(Util.ComputeCrc32(boostedResource), int.Parse(boostedQuantity), ParseMaterials(boostedMaterials.Take(MaterialSlots)), ParseTeachItem(boostedMaterials.Skip(MaterialSlots)))
                        : new LootBoost(Util.ComputeCrc32(resource), (int)(count * multipliers.GetValueOrDefault(resource, DefaultBoostMultiplier)), materials, teachItem);

                    list.Entries.Add(new ListEntry(resource, count, Parse(frequency), Places.Parse(places), materials, teachItem, boost, perks));
                    break;
                case ["meat", var material]:
                    meats.Add(material);
                    break;
            }
        }

        return (tables, lists, meats, hitLoot);
    }

    private static uint? ParseTeachItem(IEnumerable<string> options) => options.ToArray() is ["teach", var name, ..] ? Util.ComputeCrc32(name) : null;

    private static string?[] ParseMaterials(IEnumerable<string> materials) => [.. materials.Select(material => material == "-" ? null : material)];

    public static uint?[] MaterialCrcs(string?[] materials)
        => [.. materials.Select(material => material is null || material == EntityMaterial ? (uint?)null : Util.ComputeCrc32(material))];

    private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);

    public static (string Table, int Total)? HitLootOf(string token) => Data.Value.HitLoot.TryGetValue(token, out var loot) ? loot : null;

    public static bool Exists(string tableName) => Data.Value.Tables.ContainsKey(tableName);

    public static bool IsMeat(string material) => Data.Value.Meats.Contains(material);

    public static bool IsMeat(uint materialCrc) => Data.Value.Meats.Any(material => Util.ComputeCrc32(material) == materialCrc);

    public static List<LootDrop> Roll(string tableName, LootPlace place)
    {
        var drops = new List<LootDrop>();

        RollTable(tableName, place, drops, 0);

        return drops;
    }

    public static List<(LootDrop Drop, float Amount)> Expected(string tableName, LootPlace place)
    {
        var expected = new List<(LootDrop, float)>();

        ExpectTable(tableName, place, 1f, expected, 0);

        return expected;
    }

    private static void ExpectTable(string tableName, LootPlace place, float times, List<(LootDrop, float)> expected, int depth)
    {
        if (depth > MaxDepth || !Data.Value.Tables.TryGetValue(tableName, out var entries))
            return;

        foreach (var entry in entries.Where(entry => entry.Places.Allows(place)))
        {
            var share = times * entry.Quantity * Math.Clamp(entry.Percentage / 100f, 0f, 1f);

            if (!entry.IsList)
            {
                ExpectTable(entry.Name, place, share, expected, depth + 1);
                continue;
            }

            if (!Data.Value.Lists.TryGetValue(entry.Name, out var list))
                continue;

            var valid = list.Entries.Where(item => item.Places.Allows(place)).ToList();
            var total = valid.Sum(item => item.Frequency);

            foreach (var item in valid)
                expected.Add((item.Drop, share * item.Quantity * (list.AddAll ? 1f : total > 0f ? item.Frequency / total : 0f)));
        }
    }

    private static void RollTable(string tableName, LootPlace place, List<LootDrop> drops, int depth)
    {
        if (depth > MaxDepth || !Data.Value.Tables.TryGetValue(tableName, out var entries))
            return;

        foreach (var entry in entries)
        {
            if (!entry.Places.Allows(place) || Random.Shared.NextSingle() * 100 >= entry.Percentage)
                continue;

            for (var i = 0; i < entry.Quantity; i++)
            {
                if (entry.IsList)
                    RollList(entry.Name, place, drops);
                else
                    RollTable(entry.Name, place, drops, depth + 1);
            }
        }
    }

    private static void RollList(string listName, LootPlace place, List<LootDrop> drops)
    {
        if (!Data.Value.Lists.TryGetValue(listName, out var list))
            return;

        var valid = list.Entries.Where(entry => entry.Places.Allows(place)).ToList();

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
