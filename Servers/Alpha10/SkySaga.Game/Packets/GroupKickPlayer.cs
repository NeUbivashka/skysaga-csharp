namespace SkySaga.Game.Packets;

public static class GroupKickPlayer
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out _)) return false;
        if (!bitStream.ReadClientUuid(out var target)) return false;

        if (target is { } member)
            Groups.Kick(connection, member);

        return true;
    }
}
