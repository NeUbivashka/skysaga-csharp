namespace SkySaga.Game.Packets;

public static class InformWorldLiked
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var island)) return false;
        if (!bitStream.ReadInt32(1, out _)) return false;
        if (!bitStream.ReadInt32(1, out _)) return false;

        IslandPublishing.Liked(connection, island);
        return true;
    }
}