using SkySaga.Game.Database;
using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public static class LootChests
{
    private const float Reach = 8f;

    private static readonly Dictionary<string, string> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ChestMinorLootPvP"] = "ChestMinorLootPvP_LootTable",
        ["Chest_Adventure_End"] = "LootChest_Adventure",
        ["Chest_Major_Knots_Titan"] = "LootChest_Major_Knots",
        ["Chest_Minor_Knots_Titan"] = "LootChest_Minor_Knots",
    };

    public static string? TableOf(string chest)
    {
        if (!chest.StartsWith("Chest", StringComparison.OrdinalIgnoreCase))
            return null;

        if (Tables.TryGetValue(chest, out var table))
            return table;

        table = chest.Split('_') is [_, var size, var kind, "Titan"]
            ? $"LootChest_{size}_Titan_{kind.TrimEnd('s')}"
            : $"Loot{chest}";

        return LootTable.Exists(table) ? table : null;
    }

    public static bool HasTag(string chest, string? tag) => tag switch
    {
        null or "" or "Chest" => true,
        "GoldenChest" => chest == "Chest_Golden",
        "LargeChest" or "QuestChest" => chest.StartsWith("Chest_Big", StringComparison.Ordinal) || chest == "Chest_Adventure_End",
        "MajorChest" or "MinorChest" => chest.Split('_').Contains(tag[..^"Chest".Length]),
        _ => false
    };

    public static void Setup(Entity chest)
    {
        if (!chest.TryGetComponent<ClientInteractionComponent>(out var interaction)
            || !chest.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store))
            return;

        interaction.IsLootChest = true;
        interaction.OwnerOnly = false;
        store.IsLootFountain = true;
    }

    public static bool IsLootChest(Entity entity)
        => entity.TryGetComponent<ClientInteractionComponent>(out var interaction) && interaction.IsLootChest
            && entity.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store) && store.IsLootFountain
            && TableOf(entity.Name) is not null;

    public static void Open(PlayerConnection connection, Entity chest)
    {
        if (connection.CharacterId is not Guid character
            || !connection.WorldManager.CanInteract(chest, character)
            || !chest.TryGetComponent<ClientInteractionComponent>(out var interaction)
            || interaction.KeyRequirementCrc is not null and not 0
            || !chest.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store)
            || store.IsEmptyFor(character)
            || !chest.TryGetComponent<TransformComponent>(out var transform)
            || !connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var player)
            || Vector3.Distance(player.Position, transform.Position) > Reach)
        {
            Console.WriteLine($"[Chest] {chest.Name}#{chest.Id} not opened by player {connection.PlayerEntity.Id}");
            return;
        }

        if (!JobChallengeProgress.UnlockChest(connection, chest))
        {
            Console.WriteLine($"[Chest] {chest.Name}#{chest.Id} is locked for player {connection.PlayerEntity.Id}");
            return;
        }

        var table = store.IsKnownTo(character) ? null : TableOf(chest.Name);

        interaction.ReleaseKey(character);
        store.SetEmptyFor(character);
        interaction.HasBeenOpened = true;

        ResourcePickups.SpawnChestLoot(connection, chest, transform.Position, table, JobChallengeProgress.ItemsInChest(connection, chest));

        GameEvents.Record("chest.open", connection.WorldManager.Info.Id, character, new { chest = chest.Name });
        JobChallengeProgress.ChestFound(connection, chest);

        if (table is null)
            return;

        JobExperience.Grinder(connection, "Grinder_FindChest", targetCrc: Util.ComputeCrc32(chest.Name));
    }
}
