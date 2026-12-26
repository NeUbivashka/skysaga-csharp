using System.Linq;

namespace SkySaga.Game.Packets;

public static class NarrativeCompletedReceived
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadInt32(FtueScript.NarrativeWireMax, out var narrativeIndex)
            || !bitStream.ReadInt32(FtueScript.ListWireMax, out var listIndex))
            return false;

        var flag = bitStream.ReadBit();

        if (!bitStream.ReadFullWidthUInt32(out var entityId))
            return false;

        var narrative = FtueScript.Narrative(narrativeIndex);
        var list = FtueScript.List(listIndex);

        Console.WriteLine($"[NarrativeCompleted] narrative {narrativeIndex} = {narrative?.Name ?? "unknown"}, "
            + $"list {listIndex} = {list?.Name ?? "unknown"}, flag={flag}, entity {entityId}");

        if (narrative is null)
            return true;

        if (list is null)
        {
            JobChallengeProgress.NarrativeCompleted(connection, narrative.Name);
            return true;
        }

        if (!list.Narratives.Contains(narrative.Name))
            Console.WriteLine($"[NarrativeCompleted] {narrative.Name} is not in {list.Name}");

        Narratives.Completed(connection, narrative, list);

        JobChallengeProgress.NarrativeCompleted(connection, narrative.Name);
        FtueScript.Run(connection, narrative.Actions);

        if (list.Narratives.LastOrDefault() != narrative.Name)
            return true;

        FtueScript.Run(connection, list.Actions);
        JobChallengeProgress.NarrativeListCompleted(connection, list.Name);

        return true;
    }
}
