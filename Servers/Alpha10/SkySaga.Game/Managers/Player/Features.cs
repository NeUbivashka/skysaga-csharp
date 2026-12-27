using System.Linq;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Managers.Player;

public static class Features
{
    private const string EarnXp = "FTUEUnlock_Earn_XP";

    private sealed record Unlock(string Feature, string Condition, bool Invert);

    private static readonly Lazy<List<Unlock>> Unlocks = new(() =>
        [.. File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Data", "FeatureUnlocks.txt"))
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length == 3)
            .Select(parts => new Unlock(parts[0], parts[1] == "-" ? "" : parts[1], parts[2] == "1"))]);

    public static bool AreStaged(WorldKind world) => world is WorldKind.Ftue or WorldKind.CharacterCreation;

    public static List<string> For(WorldKind world, ClientJobRankComponent? jobRank)
    {
        if (!AreStaged(world) || jobRank is null)
            return [.. FeatureUnlocks.Unlocked];

        bool Done(string name) => name.Equals(EarnXp, StringComparison.OrdinalIgnoreCase)
            ? jobRank.JobList.Any(job => job.Rank > 0 || job.Experience > 0)
            : !JobChallenges.IsAfterOldCity(name) && jobRank.CompletedJobChallengeList.Contains(name, StringComparer.OrdinalIgnoreCase);

        bool Running(string name) => JobChallenges.IsFirstVisit(name)
            || jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        return [.. Unlocks.Value
            .Where(unlock => unlock.Condition.Length == 0 ? !unlock.Invert : ConditionTable.Holds(unlock.Condition, unlock.Invert, Done, Running))
            .Select(unlock => unlock.Feature)];
    }

    public static void Refresh(PlayerConnection connection)
    {
        if (!AreStaged(connection.WorldManager.Info.Kind)
            || !connection.PlayerEntity.TryGetComponent<ClientFeatureUnlockComponent>(out var unlocks)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var features = For(connection.WorldManager.Info.Kind, jobRank);
        var opened = features.Except(unlocks.UnlockedFeatures).ToList();
        var closed = unlocks.UnlockedFeatures.Except(features).ToList();

        if (opened.Count == 0 && closed.Count == 0)
            return;

        unlocks.UnlockedFeatures = features;
        Console.WriteLine($"[Features] unlocked {string.Join(", ", opened)}; locked {string.Join(", ", closed)}");
    }
}
