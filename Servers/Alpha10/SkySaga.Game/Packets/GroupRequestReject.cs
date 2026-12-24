namespace SkySaga.Game.Packets;

public static class GroupRequestReject
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var invite)) return false;
        if (!bitStream.ReadClientUuid(out _)) return false;

        if (invite is { } inviteId)
            Groups.Reject(connection, inviteId);

        return true;
    }
}
