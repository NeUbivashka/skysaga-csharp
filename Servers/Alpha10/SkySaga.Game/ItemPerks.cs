using System.Linq;
using System.Text.Json;

namespace SkySaga.Game;

public static class ItemPerks
{
    private sealed record Weighted(string Perk, float Weight);

    private sealed record Data(Dictionary<string, StatChange[]> Perks, Dictionary<string, Weighted[][]> Sets, Dictionary<string, string[]> Items);

    private sealed record Tables(Dictionary<uint, StatChange[]> Changes, Dictionary<uint, Weighted[][]> Slots);

    private static readonly Lazy<Tables> Loaded = new(Load);

    private static Tables Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "ItemPerks.json");

        if (!File.Exists(path))
        {
            Console.WriteLine($"[ItemPerks] {path} is missing: items get no random perks.");
            return new Tables([], []);
        }

        var data = JsonSerializer.Deserialize<Data>(File.ReadAllText(path))!;

        return new Tables(
            data.Perks.ToDictionary(entry => Util.ComputeCrc32(entry.Key), entry => entry.Value),
            data.Items.ToDictionary(entry => Util.ComputeCrc32(entry.Key), entry => entry.Value.SelectMany(set => data.Sets[set]).ToArray()));
    }

    public static uint[] Roll(uint itemCrc)
        => Loaded.Value.Slots.TryGetValue(itemCrc, out var slots) ? [.. slots.Select(slot => Util.ComputeCrc32(Pick(slot).Perk))] : [];

    private static Weighted Pick(Weighted[] entries)
    {
        var left = Random.Shared.NextSingle() * entries.Sum(entry => entry.Weight);

        foreach (var entry in entries)
        {
            left -= entry.Weight;

            if (left < 0)
                return entry;
        }

        return entries[^1];
    }

    public static StatChange[] ChangesOf(uint perk) => Loaded.Value.Changes.GetValueOrDefault(perk, []);

    public static uint[]? Of(Entity? item)
        => item is not null && item.TryGetComponent<ClientPerkComponent>(out var component) && component.AdditionalPerkList.Count > 0
            ? [.. component.AdditionalPerkList.Select(perk => perk.PerkCrc)]
            : null;

    public static void Set(Entity item, uint[] perks)
    {
        if (perks.Length == 0 || !item.TryGetComponent<ClientPerkComponent>(out var component))
            return;

        component.AdditionalPerkList = [.. perks.Select(perk => new PerkData(perk, 0, 0, 0, false))];
        component.InitialisedVariablePerks = true;
    }

    public static uint DurabilityWith(uint durability, uint[] perks)
        => Math.Max(1, (uint)MathF.Round(ItemCombatStatTable.Apply(durability, perks.SelectMany(ChangesOf).Where(change => change.Stat == "Health"))));
}
