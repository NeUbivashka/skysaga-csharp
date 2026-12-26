namespace SkySaga.Game.Packets;

public static class BuildingGridActivated
{
    public static bool Handle(PlayerConnection connection)
    {
        JobChallengeProgress.GridActivated(connection);
        return true;
    }
}
