namespace SkySaga.Game.Packets;

public static class GroupRequest
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var target)) return false;

        if (target is { } recipient)
            Groups.Invite(connection, recipient);

        return true;
    }
}
