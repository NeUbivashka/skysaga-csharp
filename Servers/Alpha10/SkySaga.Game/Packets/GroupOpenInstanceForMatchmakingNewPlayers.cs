namespace SkySaga.Game.Packets;

public static class GroupOpenInstanceForMatchmakingNewPlayers
{
    public static bool Handle(PlayerConnection connection)
    {
        var isOpen = connection.WorldManager.Match is EndGameMatch dungeon && dungeon.OpenToOthers(connection);

        connection.PlayerConnectionManager.BroadcastToAll(new InstanceOpenForMatchmakingNewPlayersState { IsOpen = isOpen });
        return true;
    }
}
