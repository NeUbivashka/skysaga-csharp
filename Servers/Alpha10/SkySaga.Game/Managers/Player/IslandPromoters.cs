using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class IslandPromoters
{
    public const string Action = "PromoteIslandAction";

    private static readonly uint HardCurrency = Util.ComputeCrc32("SkySagaHardCurrency");
    private static readonly uint Promoter = Util.ComputeCrc32(IslandPublishingTable.Data.PromoterItem);
    private static readonly uint CurrentPromoter = Util.ComputeCrc32("Current_Home_Island_Promoter");

    public static Guid? IslandOf(Entity item)
        => item.TryGetComponent<ClientHomeIslandReferenceComponent>(out var reference) ? reference.IslandUuid
            : item.TryGetComponent<MysteryCraftingPropertiesComponent>(out var crafted) ? crafted.Reference
            : item.TryGetComponent<BlueprintDataStoreComponent>(out var store) ? store.Project?.Id : null;

    public static bool AppliesOnCollect(uint? itemCrc) => itemCrc == Promoter;

    public static bool Collect(PlayerConnection connection, Entity item) => Apply(connection, item, IslandOf(item));

    public static void Use(PlayerConnection connection, Entity item)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || inventory.InventoryEntityList.IndexOf(item.Id) is var slot && slot < 0
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || component.InventorySlotData.Name is not { } crc || crc != Promoter && crc != CurrentPromoter)
        {
            Console.WriteLine($"[Promotion] {item.Name}#{item.Id} rejected: not a promoter of {connection.CharacterName}");
            return;
        }

        var count = component.InventorySlotData.Count;

        if (Apply(connection, item, crc == CurrentPromoter ? connection.WorldManager.Info.PublicId : IslandOf(item)))
            InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, count);
    }

    private static bool Apply(PlayerConnection connection, Entity item, Guid? island)
    {
        if (island is not { } id || connection.CharacterId is not { } characterId
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || !IsOwnPublished(connection, characterId, id)
            || !PublishStore.AddPromotions(id, component.InventorySlotData.Count))
        {
            Console.WriteLine($"[Promotion] {connection.CharacterName} may not promote {island}: not an own published island");
            return false;
        }

        connection.Send(new PromotionAddedToIsland { PromotionId = item.Id });
        Console.WriteLine($"[Promotion] {connection.CharacterName} added {component.InventorySlotData.Count} promotions to {id}.");
        return true;
    }

    private static bool IsOwnPublished(PlayerConnection connection, Guid characterId, Guid island)
        => connection.Server.Worlds.Find(island) is { } world && world.IsOwnedBy(characterId) && PublishStore.Load(island)?.CopyId is not null;

    public static void Buy(PlayerConnection connection, Guid? island)
    {
        var data = IslandPublishingTable.Data;

        if (island is not { } id || connection.CharacterId is not { } characterId || !connection.IsPlayerInitialized
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet)
            || wallet.Balance(HardCurrency) < data.PromotionCost
            || !IsOwnPublished(connection, characterId, id)
            || !PublishStore.AddPromotions(id, data.PromotionCount))
        {
            Console.WriteLine($"[Promotion] {connection.CharacterName} may not buy promotions for {island}");
            return;
        }

        wallet.Add(HardCurrency, -data.PromotionCost);
        connection.SaveState();
        ShowAdded(connection, id, data.PromotionCount);
        Console.WriteLine($"[Promotion] {connection.CharacterName} bought {data.PromotionCount} promotions for {id}, cost {data.PromotionCost}.");
    }

    private static void ShowAdded(PlayerConnection connection, Guid island, int count)
    {
        var entityManager = connection.WorldManager.EntityManager;

        if (PlayerInitializer.CreateInventoryItem(entityManager, Promoter, count, islandId: island) is not { } item)
            return;

        entityManager.RemoveEntity(item.Id);
        connection.Send(new EntityAdd { Id = item.Id, NameHash = Util.ComputeCrc32(item.Name), SyncData = item.GetSyncData(newEntity: true) });
        connection.Send(new PromotionAddedToIsland { PromotionId = item.Id });
        connection.Send(new EntityRemoved { Id = item.Id });
    }
}
