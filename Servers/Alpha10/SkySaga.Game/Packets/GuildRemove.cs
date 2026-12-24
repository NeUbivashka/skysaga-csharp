namespace SkySaga.Game.Packets;

public static class GuildRemove
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var guild)) return false;
        if (!bitStream.ReadClientUuid(out var member)) return false;

        Guilds.Remove(connection, guild, member);
        return true;
    }
}
