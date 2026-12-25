namespace SkySaga.Game.Packets;

public static class BlueprintCreationSetTags
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var creatorId) || !PublishSettings.TryReadTags(bitStream, out var tags))
            return false;

        BlueprintStudios.SetTags(connection, creatorId, tags);

        return true;
    }
}
