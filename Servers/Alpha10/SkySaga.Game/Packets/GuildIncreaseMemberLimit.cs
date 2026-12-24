namespace SkySaga.Game.Packets;

public static class GuildIncreaseMemberLimit
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var guild)) return false;

        Guilds.IncreaseMemberLimit(connection, guild);
        return true;
    }
}
