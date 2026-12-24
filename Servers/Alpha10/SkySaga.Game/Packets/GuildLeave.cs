namespace SkySaga.Game.Packets;

public static class GuildLeave
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var guild)) return false;

        Guilds.Leave(connection, guild);
        return true;
    }
}
