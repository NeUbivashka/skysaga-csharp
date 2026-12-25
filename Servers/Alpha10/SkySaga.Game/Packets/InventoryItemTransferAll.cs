using System.Linq;

namespace SkySaga.Game.Packets;

public static class InventoryItemTransferAll
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var sourceId)
            || !bitStream.ReadFullWidthUInt32(out var targetId)
            || bitStream.GetNumberOfUnreadBits() < 1)
            return false;

        var existingOnly = bitStream.ReadBit();
        var entityManager = connection.WorldManager.EntityManager;

        if (!CanTransfer(connection, (int)sourceId, (int)targetId)
            || !entityManager.TryGetEntity((int)sourceId, out var source)
            || !entityManager.TryGetEntity((int)targetId, out var target)
            || !source.TryGetComponent<ClientInventoryComponent>(out var from)
            || !target.TryGetComponent<ClientInventoryComponent>(out var to)
            || connection.WorldManager.IsPublishedDevice(source)
            || connection.WorldManager.IsPublishedDevice(target)
            || LogicDevices.IsFireworkLauncher(target)
            || target.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store) && store.IsLootFountain)
        {
            Console.WriteLine($"[Transfer] all {sourceId} -> {targetId} rejected");
            return true;
        }

        if (connection.WorldManager.IsStock(source) || connection.WorldManager.IsStock(target))
        {
            TransferStock(connection, source, from, to, existingOnly);
            return true;
        }

        var first = (int)ClientEquippedItemComponent.SlotCount;
        List<int> sourceList = [.. from.InventoryEntityList];
        List<int> targetList = [.. to.InventoryEntityList];
        var known = targetList.Skip(first)
            .Where(id => TryGetStack(entityManager, id, out _, out _))
            .ToList();
        var moved = 0;
        var left = 0;

        for (var slot = first; slot < sourceList.Count; slot++)
        {
            if (!TryGetStack(entityManager, sourceList[slot], out var item, out var stack)
                || item.Id == connection.OpeningMysteryBox?.BoxEntityId)
                continue;

            if (target == connection.PlayerEntity && stack.InventorySlotData.Name is uint currency
                && InventoryItems.CollectCurrency(connection, currency, stack.InventorySlotData.Count))
            {
                moved += stack.InventorySlotData.Count;
                sourceList[slot] = 0;
                entityManager.RemoveEntity(item.Id);
                connection.PlayerConnectionManager.BroadcastRemovedAfterSync(item.Id);
                continue;
            }

            if (existingOnly && !known.Any(id => IsSameItem(entityManager, id, item, stack)))
                continue;

            var before = stack.InventorySlotData.Count;

            Pour(entityManager, targetList, first, item, stack);

            if (stack.InventorySlotData.Count <= 0)
            {
                sourceList[slot] = 0;
                entityManager.RemoveEntity(item.Id);
                connection.PlayerConnectionManager.BroadcastRemovedAfterSync(item.Id);
                moved += before;
                continue;
            }

            var free = targetList.Count > first ? targetList.IndexOf(0, first) : -1;

            if (free < 0)
            {
                moved += before - stack.InventorySlotData.Count;
                left++;
                continue;
            }

            targetList[free] = item.Id;
            sourceList[slot] = 0;
            moved += before;
        }

        from.InventoryEntityList = sourceList;
        to.InventoryEntityList = targetList;

        connection.WorldManager.DeviceInventoryChanged(source);
        connection.WorldManager.DeviceInventoryChanged(target);

        Console.WriteLine($"[Transfer] all {source.Name}#{sourceId} -> {target.Name}#{targetId}, existing only {existingOnly}: {moved} items moved, {left} stacks left without room");
        return true;
    }

    private static void TransferStock(PlayerConnection connection, Entity source, InventoryComponent from, InventoryComponent to, bool existingOnly)
    {
        var entityManager = connection.WorldManager.EntityManager;
        var moved = 0;

        for (var slot = (int)ClientEquippedItemComponent.SlotCount; slot < from.InventoryEntityList.Count; slot++)
        {
            if (!TryGetStack(entityManager, from.InventoryEntityList[slot], out var item, out var stack))
                continue;

            var stocked = to.InventoryEntityList.Any(id => IsSameItem(entityManager, id, item, stack));

            if (source == connection.PlayerEntity ? stocked && InventoryItems.Take(connection, source.Id, slot, stack.InventorySlotData.Count) is not null
                : (stocked || !existingOnly) && InventoryItemTransfer.TakeStock(connection, item))
                moved++;
        }

        Console.WriteLine($"[Transfer] {moved} stacks {(source == connection.PlayerEntity ? "returned to" : "taken from")} the stock");
    }

    private static bool CanTransfer(PlayerConnection connection, int sourceId, int targetId)
    {
        var playerId = connection.PlayerEntity.Id;
        var other = sourceId == playerId ? targetId : targetId == playerId ? sourceId : 0;

        return other != 0
            && other != playerId
            && connection.PlayerEntity.TryGetComponent<ClientUseEntityComponent>(out var use)
            && use.UsingEntityId == other;
    }

    private static void Pour(IMapEntityManager entityManager, List<int> targetList, int first, Entity item, InventoryItemComponent stack)
    {
        var limit = StackLimitTable.Get(stack.InventorySlotData.Name);

        for (var slot = first; slot < targetList.Count && stack.InventorySlotData.Count > 0; slot++)
        {
            if (!TryGetStack(entityManager, targetList[slot], out _, out var targetStack)
                || !IsSameItem(entityManager, targetList[slot], item, stack))
                continue;

            var count = Math.Min(limit - targetStack.InventorySlotData.Count, stack.InventorySlotData.Count);

            if (count <= 0)
                continue;

            targetStack.InventorySlotData = targetStack.InventorySlotData.WithCount(targetStack.InventorySlotData.Count + count);
            stack.InventorySlotData = stack.InventorySlotData.WithCount(stack.InventorySlotData.Count - count);
        }
    }

    private static bool IsSameItem(IMapEntityManager entityManager, int candidateId, Entity item, InventoryItemComponent stack)
        => TryGetStack(entityManager, candidateId, out var candidate, out var candidateStack)
            && candidateStack.InventorySlotData.Name == stack.InventorySlotData.Name
            && candidateStack.TeachItemCrc == stack.TeachItemCrc
            && IslandPromoters.IslandOf(candidate) == IslandPromoters.IslandOf(item)
            && ResourcePickups.MaterialsOf(candidate).SequenceEqual(ResourcePickups.MaterialsOf(item));

    private static bool TryGetStack(IMapEntityManager entityManager, int entityId, out Entity item, out InventoryItemComponent stack)
    {
        stack = null!;
        item = null!;

        return entityId != 0
            && entityManager.TryGetEntity(entityId, out item!)
            && item.TryGetComponent(out stack!)
            && stack.InventorySlotData.Name is not null;
    }
}
