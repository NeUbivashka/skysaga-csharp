using System.Linq;

namespace SkySaga.Game.Packets;

public static class InventoryItemTransfer
{
    private const uint SlotMax = 0xF9;
    private const uint OptionMax = 9;

    public static bool Handle(PlayerConnection connection, BitStream bitStream) => Read(connection, bitStream, toSlot: false);

    public static bool HandleToSlot(PlayerConnection connection, BitStream bitStream) => Read(connection, bitStream, toSlot: true);

    private static bool Read(PlayerConnection connection, BitStream bitStream, bool toSlot)
    {
        if (!bitStream.ReadFullWidthUInt32(out var sourceId)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var targetId)) return false;
        if (!bitStream.ReadInt32(SlotMax, out var slot)) return false;
        if (!bitStream.ReadItemAmount(out var quantity)) return false;

        var targetSlot = -1;

        if (toSlot && !bitStream.ReadInt32(SlotMax, out targetSlot)) return false;
        if (!bitStream.ReadInt32(OptionMax, out var option)) return false;

        bitStream.ReadBit();
        bitStream.ReadBit();
        bitStream.ReadBit();

        Console.WriteLine($"[Transfer] {sourceId} slot {slot} x{quantity} -> {targetId} slot {targetSlot} (option {option})");

        Transfer(connection, (int)sourceId, (int)targetId, slot, quantity, targetSlot);

        return true;
    }

    internal static void Transfer(PlayerConnection connection, int sourceId, int targetId, int slot, int quantity, int targetSlot = -1)
    {
        Move(connection, sourceId, targetId, slot, quantity, targetSlot);

        foreach (var id in new[] { sourceId, targetId })
            if (connection.WorldManager.EntityManager.TryGetEntity(id, out var entity))
                connection.WorldManager.DeviceInventoryChanged(entity);
    }

    private static void Move(PlayerConnection connection, int sourceId, int targetId, int slot, int quantity, int targetSlot)
    {
        var entityManager = connection.WorldManager.EntityManager;

        if (!entityManager.TryGetEntity(sourceId, out var source)
            || !entityManager.TryGetEntity(targetId, out var target)
            || !source.TryGetComponent<ClientInventoryComponent>(out var from)
            || !target.TryGetComponent<ClientInventoryComponent>(out var to)
            || slot >= from.InventoryEntityList.Count
            || !entityManager.TryGetEntity(from.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var itemComponent)
            || item.Id == connection.OpeningMysteryBox?.BoxEntityId)
            return;

        var fromMail = Mailbox.IsAttachmentEntity(source);

        if (Mailbox.IsAttachmentEntity(target) || fromMail && (target != connection.PlayerEntity || !Mailbox.CanTake(connection, source, slot)))
        {
            Console.WriteLine($"[Transfer] {source.Name}#{source.Id} slot {slot} -> {target.Name}#{target.Id} rejected");
            return;
        }

        if (IsAnotherCharacter(connection, source) || IsAnotherCharacter(connection, target))
        {
            Console.WriteLine($"[Transfer] {source.Name}#{source.Id} -> {target.Name}#{target.Id} rejected: another character's inventory");
            return;
        }

        if (connection.WorldManager.IsPublishedDevice(source) || connection.WorldManager.IsPublishedDevice(target))
        {
            Console.WriteLine($"[Transfer] {source.Name}#{source.Id} -> {target.Name}#{target.Id} rejected: the island is published");
            return;
        }

        if (fromMail && connection.WorldManager.Info.HasTemporaryInventory && !(itemComponent.InventorySlotData.Name is uint attached && InventoryItems.IsWalletCurrency(connection, attached)))
        {
            Console.WriteLine($"[Transfer] {source.Name}#{source.Id} slot {slot} rejected: the inventory of a blueprint studio is not kept");
            return;
        }

        if (connection.WorldManager.IsStock(source))
        {
            if (target == connection.PlayerEntity)
                TakeStock(connection, item);

            return;
        }

        if (connection.WorldManager.IsStock(target))
        {
            if (source == connection.PlayerEntity)
                InventoryItems.Take(connection, source.Id, slot, quantity);

            return;
        }

        var count = itemComponent.InventorySlotData.Count;

        Console.WriteLine($"[Transfer] item {item.Id} = {(itemComponent.InventorySlotData.Name is uint itemCrc ? ItemTable.NameOf(ItemTable.IndexOf(itemCrc)) : "?")} x{count}, materials [{string.Join(",", ResourcePickups.MaterialsOf(item))}]");
        var moved = Math.Clamp(quantity, 1, Math.Max(count, 1));
        var materials = ResourcePickups.MaterialsOf(item);
        var name = itemComponent.InventorySlotData.Name;

        if (fromMail && IslandPromoters.AppliesOnCollect(name))
        {
            if (IslandPromoters.Collect(connection, item))
            {
                TakeFromSource(connection, from, slot, item, itemComponent, count);
                Mailbox.AttachmentTaken(connection, source, name!.Value);
            }

            return;
        }

        if (source != target && target == connection.PlayerEntity && name is uint currency && InventoryItems.CollectCurrency(connection, currency, moved))
        {
            TakeFromSource(connection, from, slot, item, itemComponent, moved);

            if (fromMail)
                Mailbox.AttachmentTaken(connection, source, currency);

            return;
        }

        if (LogicDevices.IsFireworkLauncher(source) && !connection.WorldManager.CanInteract(source, connection.CharacterId))
            return;

        if (LogicDevices.IsFireworkLauncher(target))
        {
            if (!MysteryCrafting.IsOutput(name) || to.InventoryEntityList.Any(id => id != 0)
                || !connection.WorldManager.CanInteract(target, connection.CharacterId))
            {
                Console.WriteLine($"[Transfer] {item.Name}#{item.Id} -> {target.Name}#{target.Id} rejected");
                return;
            }

            (moved, targetSlot) = (1, (int)ClientEquippedItemComponent.SlotCount);
        }

        if (targetSlot < 0 && ResourcePickups.TryFindStack(entityManager, to, name, materials, itemComponent.TeachItemCrc, IslandPromoters.IslandOf(item), moved, out var stack))
        {
            stack.InventorySlotData = stack.InventorySlotData.WithCount(stack.InventorySlotData.Count + moved);
            TakeFromSource(connection, from, slot, item, itemComponent, moved);

            if (fromMail && name is uint stacked)
                Mailbox.AttachmentTaken(connection, source, stacked);

            return;
        }

        var free = targetSlot >= 0
            ? targetSlot < to.InventoryEntityList.Count && to.InventoryEntityList[targetSlot] == 0 ? targetSlot : -1
            : to.InventoryEntityList.Count > (int)ClientEquippedItemComponent.SlotCount ? to.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount) : -1;

        if (free < 0)
        {
            Console.WriteLine($"[Transfer] {target.Name}#{target.Id} has no free slot");
            return;
        }

        Entity placed;

        if (moved >= count)
        {
            placed = item;

            if (fromMail && name is uint collected && !ItemIdentity.HasUuid(collected))
                itemComponent.InventorySlotData = itemComponent.InventorySlotData.WithoutUuid();

            List<int> sourceList = [.. from.InventoryEntityList];
            sourceList[slot] = 0;
            from.InventoryEntityList = sourceList;
        }
        else
        {
            if (name is not uint crc
                || PlayerInitializer.CreateInventoryItem(entityManager, crc, moved, materialOverrides: materials, teachItem: itemComponent.TeachItemCrc, islandId: IslandPromoters.IslandOf(item)) is not { } split)
                return;

            itemComponent.InventorySlotData = itemComponent.InventorySlotData.WithCount(count - moved);
            placed = split;
            connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = split.Id,
                NameHash = Util.ComputeCrc32(split.Name),
                SyncData = split.GetSyncData(newEntity: true)
            });
        }

        List<int> targetList = [.. to.InventoryEntityList];
        targetList[free] = placed.Id;
        to.InventoryEntityList = targetList;

        Console.WriteLine($"[Transfer] {placed.Name}#{placed.Id} -> {target.Name}#{target.Id} slot {free}");

        if (fromMail && name is uint taken)
            Mailbox.AttachmentTaken(connection, source, taken);
    }

    internal static bool TakeStock(PlayerConnection connection, Entity item)
        => item.TryGetComponent<InventoryItemComponent>(out var stock) && stock.InventorySlotData.Name is uint crc
            && InventoryItems.Give(connection, crc, stock.InventorySlotData.Count, ResourcePickups.MaterialsOf(item), unlimited: true);

    private static bool IsAnotherCharacter(PlayerConnection connection, Entity entity)
        => entity != connection.PlayerEntity && (entity.TryGetComponent<ClientEquippedItemComponent>(out _) || entity.TryGetComponent<ClientEnemyAiComponent>(out _));

    private static void TakeFromSource(PlayerConnection connection, InventoryComponent from, int slot, Entity item, InventoryItemComponent itemComponent, int moved)
    {
        if (itemComponent.InventorySlotData.Count > moved)
        {
            itemComponent.InventorySlotData = itemComponent.InventorySlotData.WithCount(itemComponent.InventorySlotData.Count - moved);
            return;
        }

        List<int> sourceList = [.. from.InventoryEntityList];
        sourceList[slot] = 0;
        from.InventoryEntityList = sourceList;

        connection.WorldManager.EntityManager.RemoveEntity(item.Id);
        connection.PlayerConnectionManager.BroadcastRemovedAfterSync(item.Id);
    }
}
