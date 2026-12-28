using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class InventoryItems
{
    public readonly record struct Taken(uint NameCrc, int Count, uint?[] Materials, uint? Durability = null, uint? TeachItem = null, Guid? IslandId = null, uint[]? Perks = null);

    public static Taken? Take(PlayerConnection connection, int ownerId, int slot, int quantity, bool keepUnlimited = false)
    {
        var entityManager = connection.WorldManager.EntityManager;

        if (ownerId != connection.PlayerEntity.Id
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || slot < 0 || slot >= inventory.InventoryEntityList.Count
            || !entityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || component.InventorySlotData.Name is not uint nameCrc
            || quantity <= 0
            || item.Id == connection.OpeningMysteryBox?.BoxEntityId)
            return null;

        if (keepUnlimited && component.InventorySlotData.IsUnlimited)
            return new Taken(nameCrc, quantity, ResourcePickups.MaterialsOf(item), TeachItem: component.TeachItemCrc);

        var count = Math.Min(quantity, component.InventorySlotData.Count);
        var materials = ResourcePickups.MaterialsOf(item);
        var durability = ItemWear.DurabilityOf(item);
        var teachItem = component.TeachItemCrc;
        var islandId = IslandPromoters.IslandOf(item);
        var perks = ItemPerks.Of(item);

        if (component.InventorySlotData.Count > count)
        {
            component.InventorySlotData = component.InventorySlotData.WithCount(component.InventorySlotData.Count - count);
            return new Taken(nameCrc, count, materials, TeachItem: teachItem, IslandId: islandId);
        }

        ReleaseFromHands(connection, inventory, slot);

        List<int> list = [.. inventory.InventoryEntityList];
        list[slot] = 0;
        inventory.InventoryEntityList = list;

        entityManager.RemoveEntity(item.Id);
        connection.PlayerConnectionManager.BroadcastRemovedAfterSync(item.Id);

        return new Taken(nameCrc, count, materials, durability, teachItem, islandId, perks);
    }

    private static void ReleaseFromHands(PlayerConnection connection, ClientInventoryComponent inventory, int slot)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
            return;

        foreach (var hand in new[] { ClientEquippedItemComponent.Slot.LeftHand, ClientEquippedItemComponent.Slot.RightHand })
            if (ItemIdentity.SlotOf(connection.WorldManager.EntityManager, inventory, equipped.RefOf((int)hand)) == slot)
                Packets.RequestUnEquipInventoryItem.Unequip(connection, (int)hand);
    }

    private static List<(int Slot, int Count)> Stacks(PlayerConnection connection, uint itemCrc, string? material)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return [];

        var materialCrc = material is null ? (uint?)null : Util.ComputeCrc32(material);

        return [.. inventory.InventoryEntityList
            .Select((id, slot) => connection.WorldManager.EntityManager.TryGetEntity(id, out var item) && item.TryGetComponent<InventoryItemComponent>(out var component)
                && component.InventorySlotData.Name == itemCrc && (materialCrc is null || ResourcePickups.MaterialsOf(item).FirstOrDefault() == materialCrc)
                    ? (slot, component.InventorySlotData.Count) : (slot, 0))
            .Where(stack => stack.Item2 > 0)];
    }

    public static int Count(PlayerConnection connection, uint itemCrc, string? material = null) => Stacks(connection, itemCrc, material).Sum(stack => stack.Count);

    public static void Spend(PlayerConnection connection, uint itemCrc, int count, string? material = null)
    {
        foreach (var (slot, available) in Stacks(connection, itemCrc, material))
        {
            if (count <= 0)
                return;

            Take(connection, connection.PlayerEntity.Id, slot, Math.Min(count, available));
            count -= available;
        }
    }

    public static void RemoveWhere(PlayerConnection connection, Func<uint, bool> matches)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        for (var slot = 0; slot < inventory.InventoryEntityList.Count; slot++)
            if (connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
                && item.TryGetComponent<InventoryItemComponent>(out var component)
                && component.InventorySlotData.Name is uint nameCrc && matches(nameCrc))
                Take(connection, connection.PlayerEntity.Id, slot, int.MaxValue);
    }

    public static bool IsWalletCurrency(PlayerConnection connection, uint nameCrc)
        => connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet)
            && wallet.WalletCurrency.CurrencyList.Exists(entry => entry.NameHash == nameCrc);

    public static bool CollectCurrency(PlayerConnection connection, uint nameCrc, int count)
    {
        if (!IsWalletCurrency(connection, nameCrc) || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return false;

        wallet.Add(nameCrc, count);
        return true;
    }

    public static int? SlotOf(PlayerConnection connection, uint itemCrc)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return null;

        var slot = inventory.InventoryEntityList.FindIndex((int)ClientEquippedItemComponent.SlotCount, id =>
            connection.WorldManager.EntityManager.TryGetEntity(id, out var entity)
            && entity.TryGetComponent<InventoryItemComponent>(out var item) && item.InventorySlotData.Name == itemCrc);

        return slot < 0 ? null : slot;
    }

    public static int GiveStacks(PlayerConnection connection, uint nameCrc, int count, uint?[]? materials = null, uint? teachItem = null, Guid? islandId = null, uint[]? perks = null)
    {
        if (CollectCurrency(connection, nameCrc, count))
            return 0;

        var limit = Math.Max(1, StackLimitTable.Get(nameCrc));

        for (var left = count; left > 0; left -= limit)
            if (!Give(connection, nameCrc, Math.Min(left, limit), materials, teachItem, islandId, perks: perks))
                return left;

        return 0;
    }

    public static bool Give(PlayerConnection connection, uint nameCrc, int count, uint?[]? materials = null, uint? teachItem = null, Guid? islandId = null, bool unlimited = false, uint[]? perks = null)
    {
        if (CollectCurrency(connection, nameCrc, count))
            return true;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return false;

        var entityManager = connection.WorldManager.EntityManager;

        if (PlayerInitializer.CreateInventoryItem(entityManager, nameCrc, count, materialOverrides: materials, teachItem: teachItem, islandId: islandId, unlimited: unlimited, perks: perks) is not { } item)
            return false;

        var limit = unlimited ? int.MaxValue : Math.Max(1, StackLimitTable.Get(nameCrc));
        var spare = ResourcePickups.StacksFor(entityManager, inventory, item).Sum(stack => (long)ResourcePickups.RoomIn(stack));
        var cells = inventory.InventoryEntityList.Select((id, slot) => (id, slot))
            .Where(cell => cell.id == 0 && cell.slot >= (int)ClientEquippedItemComponent.SlotCount).Select(cell => cell.slot).ToList();

        if (spare + (long)cells.Count * limit < count)
        {
            entityManager.RemoveEntity(item.Id);
            return false;
        }

        var left = count - ResourcePickups.FillStacks(entityManager, inventory, item, count);

        if (left <= 0)
        {
            entityManager.RemoveEntity(item.Id);
            return true;
        }

        List<int> list = [.. inventory.InventoryEntityList];
        List<Entity> placed = [];

        foreach (var cell in cells)
        {
            if (left <= 0)
                break;

            var part = Math.Min(left, limit);

            if (placed.Count > 0)
                item = PlayerInitializer.CreateInventoryItem(entityManager, nameCrc, part, materialOverrides: materials, teachItem: teachItem, islandId: islandId, perks: perks);
            else if (part != count && item.TryGetComponent<InventoryItemComponent>(out var component))
                component.InventorySlotData = component.InventorySlotData.WithCount(part);

            if (item is null)
                break;

            list[cell] = item.Id;
            placed.Add(item);
            left -= part;
        }

        inventory.InventoryEntityList = list;

        foreach (var entity in placed)
            connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true)
            });

        return true;
    }
}
