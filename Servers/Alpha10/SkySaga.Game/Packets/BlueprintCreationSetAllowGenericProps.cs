namespace SkySaga.Game.Packets;

public static class BlueprintCreationSetAllowGenericProps
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var creatorId) || !bitStream.ReadInt32(1, out var allow))
            return false;

        BlueprintStudios.SetAllowGenericProps(connection, creatorId, allow == 1);

        return true;
    }
}
