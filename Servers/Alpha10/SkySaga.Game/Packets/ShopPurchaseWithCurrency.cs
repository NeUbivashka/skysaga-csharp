using System.Linq;

namespace SkySaga.Game.Packets;

public static class ShopPurchaseWithCurrency
{
    private const uint ShopIndexMax = 1;
    private const uint ItemIndexMax = 0x7FF;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var shopOwnerId)) return false;
        if (!bitStream.ReadInt32(ShopIndexMax, out var shopIndex)) return false;
        if (!bitStream.ReadInt32(ItemIndexMax, out var itemIndex)) return false;
        var flag = bitStream.ReadBit();
        if (!bitStream.ReadFullWidthUInt32(out var quantity)) return false;

        Console.WriteLine($"[Shop] purchase owner {shopOwnerId} shop {shopIndex} item {itemIndex} flag {flag} quantity {quantity}");

        if (!connection.WorldManager.EntityManager.TryGetEntity((int)shopOwnerId, out var owner)
            || !owner.TryGetComponent<ClientShopComponent>(out var shops)
            || shopIndex >= shops.ShopList.Count
            || itemIndex >= shops.ShopList[shopIndex].Items.Count
            || !connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return true;

        var item = shops.ShopList[shopIndex].Items[itemIndex];
        var count = (long)Math.Max(1, quantity);
        var currencies = wallet.WalletCurrency.CurrencyList.Select(entry => new WalletData.CurrencyData { NameHash = entry.NameHash, Value = entry.Value }).ToList();

        var costs = flag && item.SecondList.Count > 0 ? item.SecondList : item.Costs;

        foreach (var cost in costs)
        {
            var currencyCrc = Util.ComputeCrc32(ItemTable.NameOf(cost.Item.Kind));
            var balance = currencies.FirstOrDefault(entry => entry.NameHash == currencyCrc);
            var price = cost.Quantity * count;

            if (balance is null || balance.Value < price)
            {
                Console.WriteLine($"[Shop] not enough {ItemTable.NameOf(cost.Item.Kind)}: need {price}, have {balance?.Value ?? 0}");
                return true;
            }

            balance.Value -= (int)price;
        }

        var itemName = ItemTable.NameOf(item.Item.Item.Kind);

        var bought = Util.ComputeCrc32(itemName);
        var amount = (int)(item.Item.Quantity * count);

        var teachItem = item.Item.Item.TeachItemCrc;
        var left = connection.WorldManager.Info.HasTemporaryInventory && !InventoryItems.IsWalletCurrency(connection, bought) ? amount : InventoryItems.GiveStacks(connection, bought, amount, teachItem: teachItem);

        if (left > 0)
        {
            if (!Mailbox.SendItem(connection, "SHOP_BUYBYMAIL_TITLE", "SHOP_BUYBYMAIL_BODY", bought, left, teachItem: teachItem) && left == amount)
                return true;

            connection.Send(new ShopItemsSentToMailbox { EntityId = connection.PlayerEntity.Id });
            Console.WriteLine("[Shop] inventory full, sent by mail");
        }

        wallet.WalletCurrency = new WalletData { CurrencyList = currencies };

        Console.WriteLine($"[Shop] bought {item.Item.Quantity * count} x {itemName}");
        return true;
    }
}
