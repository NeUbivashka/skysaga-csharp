using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Packets;

public static class PvPPlayerRequestJoinTeam
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(TeamComponent.NoTeam, out var team)) return false;

        (connection.WorldManager.Match as TeamMatch)?.JoinTeam(connection, (uint)team);
        return true;
    }
}
