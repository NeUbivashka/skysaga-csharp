using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class ShopPurchases
{
    private const uint MaxQuantity = 9999;

    public static void Restore(Entity player, PlayerSaveData? save)
    {
        if (!player.TryGetComponent<ClientShopItemRestrictionComponent>(out var restrictions))
            return;

        var today = JobChallenges.RefreshIndex(DateTime.UtcNow);

        SetLimits(restrictions, today, crc => (uint)(save?.ShopPurchases.Find(entry => entry.Day == today && entry.ItemCrc == crc)?.Amount ?? 0));
    }

    public static List<PlayerSaveData.ShopPurchaseEntry> Save(Entity player)
        => player.TryGetComponent<ClientShopItemRestrictionComponent>(out var restrictions)
            ? [.. restrictions.ShopItemRestrictionList.Where(entry => entry.Amount > 0)
                .Select(entry => new PlayerSaveData.ShopPurchaseEntry { Day = restrictions.RefreshIndex, ItemCrc = entry.ShopItemCrc, Amount = (int)entry.Amount })]
            : [];

    private static void SetLimits(ClientShopItemRestrictionComponent restrictions, uint day, Func<uint, uint> amountOf)
    {
        var now = DateTime.UtcNow;
        var deadLine = RakNet.RakNet.GetTime() + (ulong)(now.Date.AddDays(1) - now).TotalMilliseconds;

        restrictions.RefreshIndex = day;
        restrictions.ShopItemRestrictionList = [.. ShopTable.Limits
            .Select(limit => new ShopItemRestriction(limit.ItemCrc, deadLine, limit.Premium, limit.Normal, amountOf(limit.ItemCrc)))];
    }

    public static void RefreshIfDue(PlayerConnection connection)
    {
        var today = JobChallenges.RefreshIndex(DateTime.UtcNow);

        if (!connection.IsPlayerInitialized || connection.ShopRefreshIndex == today)
            return;

        connection.ShopRefreshIndex = today;

        foreach (var entity in connection.WorldManager.EntityManager.Entities.ToList())
            NpcShops.RefreshIfDue(entity, today);

        if (!connection.PlayerEntity.TryGetComponent<ClientShopItemRestrictionComponent>(out var restrictions) || restrictions.RefreshIndex == today)
            return;

        SetLimits(restrictions, today, _ => 0);
        connection.SaveState();
        Console.WriteLine($"[Shop] daily limits of {connection.CharacterName} refreshed (day {today})");
    }

    public static bool Buy(PlayerConnection connection, uint shopOwnerId, int shopIndex, int itemIndex, bool useAlternate, uint quantity, int? firstSlot = null)
    {
        if (!connection.WorldManager.EntityManager.TryGetEntity((int)shopOwnerId, out var owner)
            || !owner.TryGetComponent<ClientShopComponent>(out var shops)
            || shopIndex >= shops.ShopList.Count
            || itemIndex >= shops.ShopList[shopIndex].Items.Count
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return Refuse("no such offer");

        var offer = shops.ShopList[shopIndex].Items[itemIndex];
        var name = ItemTable.NameOf(offer.Item.Item.Kind);
        var count = Math.Max(1, quantity);
        var costs = useAlternate && offer.AlternateCosts.Count > 0 ? offer.AlternateCosts : offer.Costs;

        if (count > MaxQuantity)
            return Refuse($"{count} x {name} is too much at once");

        if (offer.Id is { } id && count > Remaining(connection, id))
            return Refuse($"daily limit of {name}: {Remaining(connection, id)} left, {count} asked");

        foreach (var cost in costs)
        {
            var crc = Util.ComputeCrc32(ItemTable.NameOf(cost.Item.Kind));
            var price = (long)cost.Quantity * count;
            var balance = InventoryItems.IsWalletCurrency(connection, crc) ? wallet.Balance(crc)
                : SlotsWith(connection, inventory, cost.Item, firstSlot).Sum(entry => (long)entry.Count);

            if (balance < price)
                return Refuse($"not enough {ItemTable.NameOf(cost.Item.Kind)}: need {price}, have {balance}");
        }

        var bought = Util.ComputeCrc32(name);
        var amount = (int)(offer.Item.Quantity * count);
        var teachItem = offer.Item.Item.TeachItemCrc;
        uint?[]? materials = offer.Item.Item.Amounts.Count > 0 ? [.. offer.Item.Item.Amounts] : null;
        var left = connection.WorldManager.Info.HasTemporaryInventory && !InventoryItems.IsWalletCurrency(connection, bought)
            ? amount
            : InventoryItems.GiveStacks(connection, bought, amount, materials, teachItem);

        if (left > 0)
        {
            if (!Mailbox.SendItem(connection, "SHOP_BUYBYMAIL_TITLE", "SHOP_BUYBYMAIL_BODY", bought, left, materials, teachItem) && left == amount)
                return Refuse($"no room for {name}");

            connection.Send(new ShopItemsSentToMailbox { EntityId = connection.PlayerEntity.Id });
            Console.WriteLine("[Shop] inventory full, sent by mail");
        }

        foreach (var cost in costs)
            Pay(connection, wallet, inventory, cost, (int)(cost.Quantity * count), firstSlot);

        if (offer.Id is { } limited && connection.PlayerEntity.TryGetComponent<ClientShopItemRestrictionComponent>(out var restrictions))
            restrictions.AddAmount(limited, count);

        JobChallengeProgress.Bought(connection, bought, amount);
        connection.SaveState();
        Console.WriteLine($"[Shop] {connection.CharacterName} bought {amount} x {name} for {string.Join(" + ", costs.Select(cost => $"{cost.Quantity * count} {ItemTable.NameOf(cost.Item.Kind)}"))}");
        return true;
    }

    private static bool Refuse(string reason)
    {
        Console.WriteLine($"[Shop] refused: {reason}");
        return true;
    }

    private static uint Remaining(PlayerConnection connection, uint shopItemCrc)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientShopItemRestrictionComponent>(out var restrictions)
            || restrictions.ShopItemRestrictionList.Find(entry => entry.ShopItemCrc == shopItemCrc) is not { } restriction)
            return uint.MaxValue;

        var isPremium = connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects) && aspects.PremiumExpiryTime > RakNet.RakNet.GetTime();
        var limit = isPremium ? restriction.PremiumLimit : restriction.NonPremiumLimit;

        return limit > restriction.Amount ? limit - restriction.Amount : 0;
    }

    private static void Pay(PlayerConnection connection, ClientWalletComponent wallet, ClientInventoryComponent inventory, ClientShopComponent.ItemStack cost, int price, int? firstSlot)
    {
        var name = ItemTable.NameOf(cost.Item.Kind);
        var crc = Util.ComputeCrc32(name);

        if (InventoryItems.IsWalletCurrency(connection, crc))
        {
            wallet.Add(crc, -price);
            return;
        }

        foreach (var (slot, count) in SlotsWith(connection, inventory, cost.Item, firstSlot))
        {
            if (price <= 0)
                return;

            price -= InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, Math.Min(count, price))?.Count ?? 0;
        }
    }

    private static List<(int Slot, int Count)> SlotsWith(PlayerConnection connection, ClientInventoryComponent inventory, InventoryItemRef wanted, int? firstSlot)
    {
        if (connection.WorldManager.Info.HasTemporaryInventory)
            return [];

        List<(int Slot, int Count)> found = [];

        for (var slot = (int)ClientEquippedItemComponent.SlotCount; slot < inventory.InventoryEntityList.Count; slot++)
            if (connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
                && item.TryGetComponent<InventoryItemComponent>(out var component)
                && component.InventorySlotData.Name is { } crc
                && ItemTable.IndexOf(crc) == wanted.Kind
                && !component.InventorySlotData.IsUnlimited
                && HasMaterials(ResourcePickups.MaterialsOf(item), wanted.Amounts))
                found.Add((slot, component.InventorySlotData.Count));

        return [.. found.OrderByDescending(entry => entry.Slot == firstSlot)];
    }

    private static bool HasMaterials(uint?[]? materials, List<uint?> wanted)
        => !wanted.Where((material, index) => material is not null && materials?.ElementAtOrDefault(index) != material).Any();
}
