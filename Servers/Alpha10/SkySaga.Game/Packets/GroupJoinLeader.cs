namespace SkySaga.Game.Packets;

public static class GroupJoinLeader
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        Groups.FollowLeader(connection);
        return true;
    }
}
