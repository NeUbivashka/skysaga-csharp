using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Packets;

public static class SetBuildOffScores
{
    private const uint ListEscape = 3;
    private const uint ScoreMax = 3;
    private const uint ListLimit = 0x20;

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadEscapedCount(ListEscape, out var count) || count > ListLimit) return false;

        List<(Guid User, uint Score)> scores = [];

        for (var i = 0; i < count; i++)
        {
            if (!bitStream.ReadClientUuid(out var user)) return false;
            if (!bitStream.ReadInt32(ScoreMax, out var score)) return false;

            if (user is { } target)
                scores.Add((target, (uint)score));
        }

        (connection.WorldManager.Match as BuildOffMatch)?.Vote(connection, scores);
        return true;
    }
}
