namespace SkySaga.Game.Packets;

public static class BlueprintCreationSubmit
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var creatorId) || !bitStream.ReadFullWidthUInt32(out _))
            return false;

        BlueprintStudios.Submit(connection, creatorId);

        return true;
    }
}
