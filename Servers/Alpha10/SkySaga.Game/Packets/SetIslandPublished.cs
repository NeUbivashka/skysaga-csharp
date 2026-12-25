namespace SkySaga.Game.Packets;

public static class SetIslandPublished
{
    private const uint ActionMax = 3;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var island)) return false;
        if (!PublishSettings.TryRead(bitStream, out var settings)) return false;
        if (!bitStream.ReadInt32(ActionMax, out var action)) return false;

        IslandPublishing.Request(connection, island, settings, (PublishAction)action);
        return true;
    }
}