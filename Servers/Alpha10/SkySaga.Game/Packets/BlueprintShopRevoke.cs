namespace SkySaga.Game.Packets;

public static class BlueprintShopRevoke
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var blueprint))
            return false;

        BlueprintShop.Revoke(connection, blueprint);

        return true;
    }
}
