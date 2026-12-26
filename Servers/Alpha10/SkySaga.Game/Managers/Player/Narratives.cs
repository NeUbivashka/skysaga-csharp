using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class Narratives
{
    private const string AdventurePrefix = "Narrative_AQ_";
    private const string VendorIntroPrefix = "Narrative_Intro_";

    public static void Completed(PlayerConnection connection, FtueNarrative narrative, FtueNarrativeList list)
    {
        if (!list.CompleteOnceSeen.Contains(narrative.Name)
            || !connection.PlayerEntity.TryGetComponent<ClientPlayerNarrativeComponent>(out var narratives)
            || narratives.NarrativesCompleted.Contains(narrative.Name))
            return;

        narratives.NarrativesCompleted = [.. narratives.NarrativesCompleted, narrative.Name];
        connection.SaveState();
    }

    public static void AdventureStarted(PlayerConnection connection)
        => Forget(connection, name => name.StartsWith(AdventurePrefix, StringComparison.OrdinalIgnoreCase)
            || QuestVendorTable.Vendors.Any(vendor => name.Equals(VendorIntroPrefix + vendor.Name, StringComparison.OrdinalIgnoreCase)));

    public static void QuestStarted(PlayerConnection connection, JobChallengeInfo challenge)
    {
        var needed = JobChallengeProgress.NarrativesOf(challenge);

        if (needed.Count > 0)
            Forget(connection, needed.Contains);
    }

    public static List<string> Restore(IEnumerable<string>? saved)
        => [.. (saved ?? []).Where(name => FtueScript.NarrativeWireIndex(name) > 0 && !FtueScript.ResetsOnWorldLoad(name))];

    private static void Forget(PlayerConnection connection, Func<string, bool> matches)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientPlayerNarrativeComponent>(out var narratives) && narratives.NarrativesCompleted.Any(matches))
            narratives.NarrativesCompleted = [.. narratives.NarrativesCompleted.Where(name => !matches(name))];
    }
}
