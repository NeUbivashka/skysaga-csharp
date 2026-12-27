namespace SkySaga.Game.Packets;

public static class RequestUnEquipInventoryItem
{
    private const uint LocationMax = 9;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(LocationMax, out var location)) return false;
        if (!bitStream.ReadInt32(1, out _)) return false;

        Unequip(connection, location);

        return true;
    }

    public static void Unequip(PlayerConnection connection, int location)
    {
        if (location is (int)ClientEquippedItemComponent.Slot.LeftHand or (int)ClientEquippedItemComponent.Slot.RightHand or TeamFlags.CarrySlot
            && connection.WorldManager.Match?.ItemDropped(connection, TeamFlags.CarrySlot) == true)
            return;

        if (location < ClientEquippedItemComponent.SlotCount
            && connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
        {
            if (location is (int)ClientEquippedItemComponent.Slot.LeftHand or (int)ClientEquippedItemComponent.Slot.RightHand
                && TwoHandedTable.Contains(equipped.EquippedItems[location]))
            {
                equipped.SetSlot((uint)(1 - location), 0, null);

                if (location == (int)ActionLocation.LeftHand)
                    connection.RightHandBlockId = null;
                else
                    connection.LeftHandBlockId = null;
            }

            equipped.SetSlot((uint)location, 0, null);
        }

        if (location > (int)ClientEquippedItemComponent.Slot.RightHand
            && location < ClientEquippedItemComponent.SlotCount
            && connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            && location < inventory.InventoryEntityList.Count
            && inventory.InventoryEntityList[location] != 0)
        {
            var free = inventory.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount);

            if (free >= 0)
            {
                inventory.ApplyClientPredictedSwap(location, free);
                Console.WriteLine($"[Equip] {(ClientEquippedItemComponent.Slot)location} unequipped to inventory slot {free}");
            }
        }

        if (location == (int)ActionLocation.LeftHand)
            connection.LeftHandBlockId = null;
        else if (location == (int)ActionLocation.RightHand)
            connection.RightHandBlockId = null;
    }
}
