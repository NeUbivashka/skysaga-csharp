using System.Linq;

namespace SkySaga.Game.Packets;

public static class UISettingsSetHotbarSlotItemSpec
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(ClientSettingsComponent.LastActivatedSlotMax, out var slot)) return false;
        if (!bitStream.ReadInt32(2, out var hand)) return false;
        if (!InventoryItemRef.TryDecode(bitStream, out var item)) return false;

        if (connection.PlayerEntity.TryGetComponent<ClientSettingsComponent>(out var settings) && hand <= 1)
        {
            var otherHand = (uint)(1 - hand);
            var other = settings.HotbarItems[slot * 2 + otherHand];

            item.ItemUuid = OwnedUuid(connection, item);
            settings.SetHotbarItem((uint)slot, (uint)hand, item);

            if (TwoHandedTable.Contains(item.Kind))
                settings.SetHotbarItem((uint)slot, otherHand, item);
            else if (other is not null && (TwoHandedTable.Contains(other.Kind) || item.ItemUuid is { } uuid && other.ItemUuid == uuid))
                settings.SetHotbarItem((uint)slot, otherHand, null);
        }

        Console.WriteLine($"[Hotbar] slot {slot} hand {hand} = {ItemTable.NameOf(item.Kind)} ({item.Kind})");

        return true;
    }

    private static Guid? OwnedUuid(PlayerConnection connection, InventoryItemRef item)
    {
        if (item.ItemUuid is not { } named || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return item.ItemUuid;

        Guid? sameKind = null;

        foreach (var entityId in inventory.InventoryEntityList)
        {
            if (entityId == 0 || !connection.WorldManager.EntityManager.TryGetEntity(entityId, out var entity)
                || !entity.TryGetComponent<InventoryItemComponent>(out var owned)
                || !Guid.TryParse(owned.InventorySlotData.ItemUUID, out var uuid))
                continue;

            if (uuid == named)
                return named;

            if (sameKind is null && owned.InventorySlotData.Name is uint name && ItemTable.IndexOf(name) == item.Kind
                && owned.TeachItemCrc == item.TeachItemCrc && ResourcePickups.MaterialsOf(entity).SequenceEqual(item.Amounts))
                sameKind = uuid;
        }

        return sameKind ?? named;
    }
}
