using System.Linq;

namespace SkySaga.Game.Packets;

public static class RepairItem
{
    private const uint SlotMax = 0xF9;

    private static readonly uint Coins = Util.ComputeCrc32("Coins");

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var ownerId)) return false;
        if (!bitStream.ReadInt32(SlotMax, out var slot)) return false;

        var entityManager = connection.WorldManager.EntityManager;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || slot >= inventory.InventoryEntityList.Count
            || !entityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var component)
            || component.InventorySlotData.Name is not uint crc
            || !item.TryGetComponent<ClientDurabilityComponent>(out var durability)
            || RepairCost.For(crc, durability.Durability, durability.DurabilityMax) is not { } cost)
        {
            Console.WriteLine($"[Repair] entity {ownerId} slot {slot}: nothing to repair");
            return true;
        }

        var name = ItemTable.NameOf(ItemTable.IndexOf(crc));

        if (!TryPay(connection, inventory, cost))
        {
            Console.WriteLine($"[Repair] {name} not repaired, the player cannot pay {Describe(cost)}");
            return true;
        }

        durability.Durability = durability.DurabilityMax;
        JobChallengeProgress.Repaired(connection, crc);
        JobExperience.Grinder(connection, "Grinder_Repair", itemSpec: new InventoryItemRef { Kind = ItemTable.IndexOf(crc), Amounts = [.. ResourcePickups.MaterialsOf(item)] });

        Console.WriteLine($"[Repair] {name} repaired for {Describe(cost)} (entity {ownerId})");
        return true;
    }

    private static bool TryPay(PlayerConnection connection, ClientInventoryComponent inventory, RepairCost cost)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            return false;

        if (wallet.Balance(Coins) < cost.Coins)
            return false;

        List<(int Slot, int Quantity)> takes = [];

        foreach (var (itemCrc, quantity) in cost.Items)
        {
            var left = quantity;

            for (var slot = (int)ClientEquippedItemComponent.SlotCount; slot < inventory.InventoryEntityList.Count && left > 0; slot++)
            {
                if (!connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var entity)
                    || !entity.TryGetComponent<InventoryItemComponent>(out var stack)
                    || stack.InventorySlotData.Name != itemCrc)
                    continue;

                var taken = Math.Min(left, stack.InventorySlotData.Count);
                takes.Add((slot, taken));
                left -= taken;
            }

            if (left > 0)
                return false;
        }

        foreach (var (slot, quantity) in takes)
            InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, quantity);

        wallet.Add(Coins, -(int)cost.Coins);

        return true;
    }

    private static string Describe(RepairCost cost)
        => string.Join(" + ", cost.Items.Select(entry => $"{entry.Value} x {ItemTable.NameOf(ItemTable.IndexOf(entry.Key))}").Prepend($"{cost.Coins} coins"));
}
