using System.Globalization;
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
    float FinalWeaponLevel, float FinalWeaponLevelModifier, float HealthRegenRate, float HealthRegenPause)
{
    public static readonly ItemCombatStats None = new(0, 0, 0, 0, 0, 0, 1, 1, 0, 0);

    public ItemCombatStats With(ItemCombatStats other) => new(
        WeaponLevel + other.WeaponLevel,
        WeaponLevelModifier + other.WeaponLevelModifier,
        ArmourLevel + other.ArmourLevel,
        KnockbackDistance + other.KnockbackDistance,
        KnockbackStrength + other.KnockbackStrength,
        KnockbackResistance + other.KnockbackResistance,
        FinalWeaponLevel * other.FinalWeaponLevel,
        FinalWeaponLevelModifier * other.FinalWeaponLevelModifier,
        HealthRegenRate + other.HealthRegenRate,
        HealthRegenPause + other.HealthRegenPause);
}

public sealed record StatChange(string Stat, string Operation, float Value, bool Final, StatCondition Condition);

public sealed record StatCondition(string Test, bool Invert, string? Value, bool OfTarget, StatCondition[]? Of);

public static class ItemCombatStatTable
{
    private static readonly string[] Operations = ["Add", "Multiply", "Override"];

    private sealed record Item(Dictionary<string, float> Stats, StatChange[] Changes);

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

    public static ItemCombatStats Get(uint itemCrc, HitContext hit, Entity wearer, IEnumerable<uint> rolled)
    {
        if (!Items.Value.TryGetValue(itemCrc, out var item))
            return ItemCombatStats.None;

        List<StatChange> active = [.. item.Changes.Concat(rolled.SelectMany(ItemPerks.ChangesOf)).Where(change => Holds(change.Condition, hit, wearer))];

        float Stat(string name) => Apply(item.Stats.GetValueOrDefault(name), active.Where(change => !change.Final && change.Stat == name));
        float FinalAdded(string name) => active.Where(change => change.Final && change.Stat == name && change.Operation == "Add").Sum(change => change.Value);
        float Final(string name) => Apply(1, active.Where(change => change.Final && change.Stat == name && change.Operation != "Add"));

        return new ItemCombatStats(
            Stat("WeaponLevel") + FinalAdded("WeaponLevel"), Stat("WeaponLevelModifier") + FinalAdded("WeaponLevelModifier"), Stat("ArmourLevel") + Stat("ArmourLevelModifier"),
            Stat("KnockbackDistance"), Stat("KnockbackStrength"), Stat("KnockbackResistance"),
            Final("WeaponLevel"), Final("WeaponLevelModifier"), Stat("BaseHealthRegenRate"), Stat("HealthRegenPauseTime"));
    }

    internal static float Apply(float value, IEnumerable<StatChange> changes)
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

    private static bool Holds(StatCondition condition, HitContext hit, Entity wearer)
    {
        var result = condition.Test switch
        {
            "Always" => true,
            "ConditionOrList" => condition.Of!.Any(entry => Holds(entry, hit, wearer)),
            "ConditionAndList" => condition.Of!.All(entry => Holds(entry, hit, wearer)),
            "GameModeIs" => hit.GameMode.ToString().Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
            "BiomeIs" => hit.Biome.Equals(condition.Value, StringComparison.OrdinalIgnoreCase),
            "EntityHasTag" => (condition.OfTarget ? hit.Target : hit.Source).TextListParameter("taglist").Contains(condition.Value!, StringComparer.OrdinalIgnoreCase),
            "PlayersNearby" => wearer.TryGetComponent<ClientPerkComponent>(out var perks) && perks.NumberOfNearbyPlayers >= int.Parse(condition.Value!, CultureInfo.InvariantCulture),
            "HealthFractionAtMost" => wearer.TryGetComponent<ClientHealthComponent>(out var health) && health.MaxHP > 0
                && (health.SyncedFullHPValues ?? health.MaxHP) / (float)health.MaxHP <= float.Parse(condition.Value!, CultureInfo.InvariantCulture),
            _ => false
        };

        return result != condition.Invert;
    }
}
