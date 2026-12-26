namespace SkySaga.Game;

public static class ItemIdentity
{
    public static bool HasUuid(uint itemCrc) => !UnequippableTable.Contains(itemCrc) && StackLimitTable.Get(itemCrc) <= 1;

    public static Guid? UuidOf(InventoryItemComponent item) => Guid.TryParse(item.InventorySlotData.ItemUUID, out var uuid) ? uuid : null;

    public static InventoryItemRef RefOf(Entity entity, InventoryItemComponent item) => new()
    {
        Kind = ItemTable.IndexOf(item.InventorySlotData.Name ?? 0),
        Amounts = [.. ResourcePickups.MaterialsOf(entity)],
        TeachItemCrc = item.TeachItemCrc,
        ItemUuid = UuidOf(item),
        DetailUuid = InventoryItemRef.DetailOf(entity),
    };

    public static int SlotOf(IMapEntityManager entityManager, ClientInventoryComponent inventory, InventoryItemRef reference)
    {
        if (reference.Kind == 0)
            return -1;

        for (var slot = 0; slot < inventory.InventoryEntityList.Count; slot++)
            if (inventory.InventoryEntityList[slot] is not 0 and var id
                && entityManager.TryGetEntity(id, out var entity)
                && entity.TryGetComponent<InventoryItemComponent>(out var item)
                && RefOf(entity, item).IsSameItem(reference))
                return slot;

        return -1;
    }

    public static Entity? Held(PlayerConnection connection, int hand)
        => connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            && connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped)
            && SlotOf(connection.WorldManager.EntityManager, inventory, equipped.RefOf(hand)) is >= 0 and var slot
            && connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var entity) ? entity : null;
}
