namespace SkySaga.Game.Packets;

public static class GuildInvitationResult
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var guild)) return false;

        Guilds.AnswerInvitation(connection, guild, bitStream.ReadBit());
        return true;
    }
}
