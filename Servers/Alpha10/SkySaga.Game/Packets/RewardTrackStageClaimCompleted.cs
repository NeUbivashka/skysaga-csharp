namespace SkySaga.Game.Packets;

public static class RewardTrackStageClaimCompleted
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32((uint)JobChallengeTable.Count, out var challenge)) return false;
        if (!bitStream.ReadClientUuid(out var island)) return false;

        IslandRewardTrack.Claim(connection, challenge - 1, island);
        return true;
    }
}