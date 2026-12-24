namespace SkySaga.Game.Packets;

public static class GuildInvite
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var guild)) return false;
        if (!bitStream.ReadClientUuid(out _)) return false;
        if (!bitStream.ReadClientUuid(out var recipient)) return false;

        Guilds.Invite(connection, guild, recipient);
        return true;
    }
}
