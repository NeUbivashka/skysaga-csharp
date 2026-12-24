namespace SkySaga.Game.Packets;

public static class GroupLeave
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        Groups.Leave(connection);
        return true;
    }
}
