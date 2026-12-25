namespace SkySaga.Game.Packets;

public static class BlueprintRequestSourceData
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var blueprint))
            return false;

        BlueprintShop.SendSource(connection, blueprint);

        return true;
    }
}
