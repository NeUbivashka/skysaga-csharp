namespace SkySaga.Game.Packets;

public static class ShopPurchaseWithInventoryItem
{
    private const uint ShopIndexMax = 1;
    private const uint ItemIndexMax = 0x7FF;
    private const uint SlotMax = 0xF9;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var shopOwnerId)) return false;
        if (!bitStream.ReadInt32(ShopIndexMax, out var shopIndex)) return false;
        if (!bitStream.ReadInt32(ItemIndexMax, out var itemIndex)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var inventoryOwnerId)) return false;
        if (!bitStream.ReadInt32(SlotMax, out var slot)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var quantity)) return false;

        Console.WriteLine($"[Shop] conversion owner {shopOwnerId} shop {shopIndex} item {itemIndex} from {inventoryOwnerId} slot {slot} quantity {quantity}");

        return inventoryOwnerId != connection.PlayerEntity.Id
            || ShopPurchases.Buy(connection, shopOwnerId, (int)shopIndex, (int)itemIndex, false, quantity, (int)slot);
    }
}
