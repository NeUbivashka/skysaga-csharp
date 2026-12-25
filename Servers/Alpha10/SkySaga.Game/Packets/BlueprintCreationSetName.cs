namespace SkySaga.Game.Packets;

public static class BlueprintCreationSetName
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var creatorId))
            return false;

        BlueprintStudios.SetName(connection, creatorId, bitStream.ReadString());

        return true;
    }
}
