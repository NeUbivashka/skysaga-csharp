namespace SkySaga.Game.Packets;

public static class BlueprintShopPurchaseStudioScroll
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        BlueprintShop.TakeScroll(connection);
        return true;
    }
}
