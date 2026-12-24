using SkySaga.Game.Managers.Player;

namespace SkySaga.Game.Packets;

public static class FullScreenVideoCompleted
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (PlayFullScreenVideo.Name(bitStream) is not { } video)
            return false;

        Console.WriteLine($"[FullScreenVideoCompleted] {video}");

        connection.CurrentVideoFileName = null;
        JobChallengeProgress.VideoWatched(connection, video);

        return true;
    }
}
