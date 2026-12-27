namespace SkySaga.Game.Packets;

public static class PlayerAcceptedFriendInvite
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadClientUuid(out var character))
            return false;

        SystemFriends.Accept(connection, character);

        return true;
    }
}
