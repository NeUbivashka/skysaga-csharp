using SkySaga.Game.Database;
using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public static class LootChests
{
    private const float Reach = 8f;
    private const string GrandChest = "Chest_EndGame";
    private const string QuestTable = "LootChest_Big";

    private static readonly Dictionary<string, string> Tables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ChestMinorLootPvP"] = "ChestMinorLootPvP_LootTable",
        [GrandChest] = "Loot_Chest_MasterTier",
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
        "LargeChest" or "QuestChest" => chest.StartsWith("Chest_Big", StringComparison.Ordinal) || chest is "Chest_Adventure_End" or GrandChest,
        "MajorChest" or "MinorChest" => chest.Split('_').Contains(tag[..^"Chest".Length]),
        _ => false
    };

    public static void Setup(Entity chest, bool isQuest)
    {
        if (!chest.TryGetComponent<ClientInteractionComponent>(out var interaction)
            || !chest.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store))
            return;

        interaction.IsLootChest = true;
        interaction.OwnerOnly = false;
        interaction.KeyRequirementCrc = isQuest ? null : KeyRequirementTable.LockOf(chest.Name);
        store.IsLootFountain = true;
    }

    public static bool IsLootChest(Entity entity)
        => entity.TryGetComponent<ClientInteractionComponent>(out var interaction) && interaction.IsLootChest
            && entity.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store) && store.IsLootFountain
            && TableOf(entity.Name) is not null;

    private static bool PayKeys(PlayerConnection connection, ClientInteractionComponent interaction, Guid character)
    {
        if (interaction.KeyRequirementCrc is not { } crc || interaction.IsPaidBy(character))
            return true;

        if (KeyRequirementTable.Find(crc) is not { } requirement
            || requirement.Items.Any(key => InventoryItems.Count(connection, key.Crc, key.Material) < key.Count))
            return false;

        foreach (var key in requirement.Items.Where(key => key.Consumed))
            InventoryItems.Spend(connection, key.Crc, key.Count, key.Material);

        interaction.PaidBy(character);
        return true;
    }

    public static void Open(PlayerConnection connection, Entity chest)
    {
        if (connection.CharacterId is not Guid character
            || !connection.WorldManager.CanInteract(chest, character)
            || !chest.TryGetComponent<ClientInteractionComponent>(out var interaction)
            || !chest.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store)
            || store.IsEmptyFor(character)
            || !chest.TryGetComponent<TransformComponent>(out var transform)
            || !connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var player)
            || Vector3.Distance(player.Position, transform.Position) > Reach)
        {
            Console.WriteLine($"[Chest] {chest.Name}#{chest.Id} not opened by player {connection.PlayerEntity.Id}");
            return;
        }

        if (!PayKeys(connection, interaction, character) || !JobChallengeProgress.UnlockChest(connection, chest))
        {
            Console.WriteLine($"[Chest] {chest.Name}#{chest.Id} is locked for player {connection.PlayerEntity.Id}");
            return;
        }

        var table = store.IsKnownTo(character) ? null
            : chest.Name == GrandChest && connection.WorldManager.Landmarks.QuestOf(chest.Id) is not null ? QuestTable : TableOf(chest.Name);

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
