using System.Linq;
using System.Text.Json;

namespace SkySaga.Game;

public sealed record HitContext(GameMode GameMode, string Biome, Entity Source, Entity Target)
{
    public static HitContext Of(IWorldManager world, Entity source, Entity target)
        => new(world.Info.GameMode, MapSettings.BiomeOf(world.Definition.Spec), source, target);
}

public readonly record struct ItemCombatStats(
    float WeaponLevel, float WeaponLevelModifier, float ArmourLevel,
    float KnockbackDistance, float KnockbackStrength, float KnockbackResistance,
    float FinalWeaponLevel, float FinalWeaponLevelModifier)
{
    public static readonly ItemCombatStats None = new(0, 0, 0, 0, 0, 0, 1, 1);

    public ItemCombatStats With(ItemCombatStats other) => new(
        WeaponLevel + other.WeaponLevel,
        WeaponLevelModifier + other.WeaponLevelModifier,
        ArmourLevel + other.ArmourLevel,
        KnockbackDistance + other.KnockbackDistance,
        KnockbackStrength + other.KnockbackStrength,
        KnockbackResistance + other.KnockbackResistance,
        FinalWeaponLevel * other.FinalWeaponLevel,
        FinalWeaponLevelModifier * other.FinalWeaponLevelModifier);
}

public static class ItemCombatStatTable
{
    private static readonly string[] Operations = ["Add", "Multiply", "Override"];

    private sealed record Item(Dictionary<string, float> Stats, Change[] Changes);

    private sealed record Change(string Stat, string Operation, float Value, bool Final, Condition Condition);

    private sealed record Condition(string Test, bool Invert, string? Value, bool OfTarget, Condition[]? Of);

    private static readonly Lazy<Dictionary<uint, Item>> Items = new(Load);

    private static Dictionary<uint, Item> Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ItemCombatStats.json");

        if (!File.Exists(path))
        {
            Console.WriteLine($"[ItemCombatStatTable] {path} is missing: items give no strength and no defence.");
            return [];
        }

        return JsonSerializer.Deserialize<Dictionary<string, Item>>(File.ReadAllText(path))!
            .ToDictionary(entry => Util.ComputeCrc32(entry.Key), entry => entry.Value);
    }

    public static ItemCombatStats Get(uint itemCrc, HitContext hit)
    {
        if (!Items.Value.TryGetValue(itemCrc, out var item))
            return ItemCombatStats.None;

        List<Change> active = [.. item.Changes.Where(change => Holds(change.Condition, hit))];

        float Stat(string name) => Apply(item.Stats.GetValueOrDefault(name), active.Where(change => !change.Final && change.Stat == name));
        float Final(string name) => Apply(1, active.Where(change => change.Final && change.Stat == name));

        return new ItemCombatStats(
            Stat("WeaponLevel"), Stat("WeaponLevelModifier"), Stat("ArmourLevel") + Stat("ArmourLevelModifier"),
            Stat("KnockbackDistance"), Stat("KnockbackStrength"), Stat("KnockbackResistance"),
            Final("WeaponLevel"), Final("WeaponLevelModifier"));
    }

    private static float Apply(float value, IEnumerable<Change> changes)
    {
        foreach (var change in changes.OrderBy(change => Array.IndexOf(Operations, change.Operation)))
            value = change.Operation switch
            {
                "Add" => value + change.Value,
                "Multiply" => value * change.Value,
                _ => change.Value
            };

        return value;
    }

    private static bool Holds(Condition condition, HitContext hit)
    {
        var result = condition.Test switch
        {
            "Always" => true,
            "ConditionOrList" => condition.Of!.Any(entry => Holds(entry, hit)),
            "ConditionAndList" => condition.Of!.All(entry => Holds(entry, hit)),
            "GameModeIs" => hit.GameMode.ToString().Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
            "BiomeIs" => hit.Biome.Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
            "EntityHasTag" => (condition.OfTarget ? hit.Target : hit.Source).TextListParameter("taglist").Contains(condition.Value!, StringComparer.OrdinalIgnoreCase),
            _ => false
        };

        return result != condition.Invert;
    }
}
