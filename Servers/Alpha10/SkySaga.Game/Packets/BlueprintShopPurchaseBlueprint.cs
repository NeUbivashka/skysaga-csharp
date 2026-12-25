namespace SkySaga.Game.Packets;

public static class BlueprintShopPurchaseBlueprint
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var blueprint) || !bitStream.ReadInt32(1, out var hard))
            return false;

        BlueprintShop.Buy(connection, blueprint, hard == 1);

        return true;
    }
}
