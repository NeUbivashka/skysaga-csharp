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
        var useAlternate = bitStream.ReadBit();
        if (!bitStream.ReadFullWidthUInt32(out var quantity)) return false;

        Console.WriteLine($"[Shop] purchase owner {shopOwnerId} shop {shopIndex} item {itemIndex} alternate {useAlternate} quantity {quantity}");

        return ShopPurchases.Buy(connection, shopOwnerId, (int)shopIndex, (int)itemIndex, useAlternate, quantity);
    }
}
