using System.Buffers.Binary;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace SkySaga.Game;

public static class MysteryCrafting
{
    public readonly record struct Stat(int Number, uint Colour);

    private sealed record StatRule(string Input, int[] Slots, string Pick, bool IsColour, Dictionary<string, float> Map,
        float Multiply, float Add, float? Min, float? Max);

    private sealed record Ingredient(int Value, string Rarity);

    private sealed record Rules(string Output, StatRule[] Stats, Dictionary<string, Ingredient> Ingredients, Dictionary<string, string> MaterialColours);

    private sealed record Table(Rules Rules, uint Output, Dictionary<uint, string> Colours);

    public const int NumberUnset = -0x40000;

    private const float NumberScale = 256f;
    private const string NoColour = "None";
    private const int ColourBits = 4;

    private static readonly Lazy<Table> Data = new(Load);

    private static Table Load()
    {
        var rules = JsonSerializer.Deserialize<Rules>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "MysteryCrafting.json")))!;

        return new Table(rules, Util.ComputeCrc32(rules.Output), rules.MaterialColours.ToDictionary(pair => Util.ComputeCrc32(pair.Key), pair => pair.Value));
    }

    public static bool IsOutput(uint? itemCrc) => itemCrc == Data.Value.Output;

    public static Guid? Craft(string output, IReadOnlyList<InventoryItemRef> inputs)
    {
        var table = Data.Value;

        if (!output.Equals(table.Rules.Output, StringComparison.OrdinalIgnoreCase))
            return null;

        return Pack([.. table.Rules.Stats.Select(rule => Evaluate(table, rule, inputs))]);
    }

    private static Stat Evaluate(Table table, StatRule rule, IReadOnlyList<InventoryItemRef> inputs)
    {
        var values = rule.Slots.Where(slot => slot < inputs.Count).Select(slot => InputValue(table, rule, inputs[slot])).Order().ToList();
        var value = values.Count == 0 ? 0f : rule.Pick == "Max" ? values[^1] : values[0];

        if (rule.IsColour)
            return new Stat(NumberUnset, (uint)value);

        value = value * rule.Multiply + rule.Add;

        if (rule is { Min: { } min, Max: { } max })
            value = Math.Clamp(value, min, max);

        return new Stat((int)(value * NumberScale), 0);
    }

    private static float InputValue(Table table, StatRule rule, InventoryItemRef input)
    {
        var ingredient = table.Rules.Ingredients.GetValueOrDefault(ItemTable.NameOf(input.Kind));

        return rule.Input switch
        {
            "Value" => ingredient?.Value ?? 0,
            "Rarity" => rule.Map.GetValueOrDefault(ingredient?.Rarity ?? ""),
            _ => rule.Map.GetValueOrDefault(ColourOf(table, input))
        };
    }

    private static string ColourOf(Table table, InventoryItemRef input)
        => input.Amounts is [{ } material, ..] ? table.Colours.GetValueOrDefault(material, NoColour) : NoColour;

    private static Guid Pack(Stat[] stats)
    {
        var bytes = new byte[16];
        var offset = 0;
        var colours = 0;

        for (var i = 0; i < stats.Length; i++)
        {
            if (Data.Value.Rules.Stats[i].IsColour)
            {
                colours = colours << ColourBits | (int)stats[i].Colour;
                continue;
            }

            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset), (ushort)Math.Clamp(stats[i].Number, 0, ushort.MaxValue));
            offset += sizeof(ushort);
        }

        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(offset), (ushort)colours);
        return new Guid(bytes, bigEndian: true);
    }

    public static Stat[] Unpack(Guid reference)
    {
        var bytes = reference.ToByteArray(bigEndian: true);
        var rules = Data.Value.Rules.Stats;
        var stats = new Stat[rules.Length];
        var offset = 0;
        var shift = rules.Count(rule => rule.IsColour) * ColourBits;
        var colours = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(rules.Count(rule => !rule.IsColour) * sizeof(ushort)));

        for (var i = 0; i < stats.Length; i++)
        {
            if (rules[i].IsColour)
            {
                shift -= ColourBits;
                stats[i] = new Stat(NumberUnset, (uint)(colours >> shift & (1 << ColourBits) - 1));
                continue;
            }

            stats[i] = new Stat(BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset)), 0);
            offset += sizeof(ushort);
        }

        return stats;
    }

    public static string Describe(Guid reference)
        => string.Concat(Unpack(reference).Select((stat, i) =>
            (Data.Value.Rules.Stats[i].IsColour ? (int)stat.Colour : stat.Number).ToString(CultureInfo.InvariantCulture) + ":"));
}
