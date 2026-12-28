using System.Globalization;
using System.Linq;

namespace SkySaga.Game;

public sealed record Perk(string Name, bool Stackable, string[] Effects);

public sealed record PeriodicPerkEffect(string Action, float IntervalSeconds, float Hp);

public sealed record PerkEntry(string Perk, float DurationSeconds, string? Condition, bool InvertCondition);

public sealed record PerkCondition(string Name, string? Event, int Hits, string[] AnyOf, bool Invert);

public static class PerkTable
{
    private const string FoodHealthStat = "FoodHealthBoostMultiplier";
    private const string RunSpeedStat = "RunSpeed";

    private sealed record Data(Dictionary<string, Perk> Perks, Dictionary<string, PeriodicPerkEffect> Periodic,
        Dictionary<string, PerkEntry[]> Actions, Dictionary<string, PerkCondition> Conditions, Dictionary<uint, float> FoodHealth,
        HashSet<(ushort Item, string Perk)> Items, Dictionary<string, float> Speeds, Dictionary<string, string[]> Strikes);

    private static readonly Lazy<Data> Table = new(Load);

    private static Data Load()
    {
        var data = new Data(new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase),
            new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase), [], [],
            new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));
        var foodEffects = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        var materialPerks = new List<(string Material, string Perk)>();
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "Perks.txt");

        if (!File.Exists(path))
            return data;

        foreach (var line in File.ReadLines(path))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var fields = parts.Skip(2).Where(part => part.Contains('=')).Select(part => part.Split('=', 2))
                .ToDictionary(field => field[0], field => field[1]);

            switch (parts)
            {
                case ["perk", var name, ..]:
                    data.Perks[name] = new Perk(name, fields["stackable"] == "1", fields["effects"] == "-" ? [] : fields["effects"].Split(','));
                    break;
                case ["perkeffect", var name, "periodic", ..]:
                    data.Periodic[name] = new PeriodicPerkEffect(fields["action"], Number(fields["interval"]), Number(fields["hp"]));
                    break;
                case ["perkeffect", var name, "statchange", ..] when fields["stat"] == FoodHealthStat && fields["op"] == "Multiply":
                    foodEffects[name] = Number(fields["value"]);
                    break;
                case ["perkeffect", var name, "statchange", ..] when fields["stat"] == RunSpeedStat && fields["op"] == "Multiply" && fields["condition"] == "-":
                    data.Speeds[name] = Number(fields["value"]);
                    break;
                case ["strikeperk", var equipped, .. var actions]:
                    data.Strikes[equipped] = actions;
                    break;
                case ["materialperk", var material, var perk]:
                    materialPerks.Add((material, perk));
                    break;
                case ["itemperk", var item, var perk]:
                    data.Items.Add((ItemTable.IndexOf(item), perk));
                    break;
                case ["applyperk", var action, ..]:
                    data.Actions[action] = [.. parts[2..].Select(Entry)];
                    break;
                case ["perkcondition", var name, "or", var refs, ..]:
                    data.Conditions[name] = new PerkCondition(name, null, 0, refs.Split(','), fields["invert"] == "1");
                    break;
                case ["perkcondition", var name, ..] when fields.ContainsKey("event"):
                    data.Conditions[name] = new PerkCondition(name, fields["event"], int.Parse(fields["hits"]), [], fields["invert"] == "1");
                    break;
            }
        }

        foreach (var (material, perk) in materialPerks)
            if (data.Perks.TryGetValue(perk, out var info))
                data.FoodHealth[Util.ComputeCrc32(material)] = info.Effects
                    .Where(foodEffects.ContainsKey)
                    .Aggregate(1f, (total, effect) => total * foodEffects[effect]);

        return data;

        static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        static PerkEntry Entry(string field)
        {
            var entry = field.Split(':');
            var condition = entry[2] == "-" ? null : entry[2].TrimStart('!');
            return new PerkEntry(entry[0], Number(entry[1]), condition, entry[2].StartsWith('!'));
        }
    }

    public static float FoodHealthMultiplier(IEnumerable<uint?> materials)
        => materials.OfType<uint>().Aggregate(1f, (total, material) => total * Table.Value.FoodHealth.GetValueOrDefault(material, 1f));

    public static bool ItemHas(ushort item, string perk) => Table.Value.Items.Contains((item, perk));

    public static float RunSpeedFactor(Perk perk)
        => perk.Effects.Aggregate(1f, (total, effect) => total * Table.Value.Speeds.GetValueOrDefault(effect, 1f));

    public static string[] AppliedByStrike(string equippedAction) => Table.Value.Strikes.GetValueOrDefault(equippedAction, []);

    public static bool TryGetPerk(string name, out Perk perk) => Table.Value.Perks.TryGetValue(name, out perk!);

    public static bool TryGetPeriodic(string effect, out PeriodicPerkEffect periodic) => Table.Value.Periodic.TryGetValue(effect, out periodic!);

    public static bool TryGetAction(string entityAction, out PerkEntry[] entries) => Table.Value.Actions.TryGetValue(entityAction, out entries!);

    public static bool TryGetCondition(string name, out PerkCondition condition) => Table.Value.Conditions.TryGetValue(name, out condition!);
}
