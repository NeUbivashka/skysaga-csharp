using System.Linq;
using SkySaga.Data;
using SkySaga.Data.Entities;
using SkySaga.Game.Managers.World;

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

    private static bool IsOldCity(WorldInfo world) => world.Kind is WorldKind.Ftue or WorldKind.CharacterCreation;

    private static bool AreStaged(WorldInfo world, ClientJobRankComponent jobRank) => IsOldCity(world) || JobChallenges.IsInTutorial(jobRank.CompletedJobChallengeList);

    public static List<string> For(WorldInfo world, ClientJobRankComponent? jobRank, Guid? character)
    {
        if (jobRank is null || !AreStaged(world, jobRank))
            return [.. FeatureUnlocks.Unlocked];

        bool Done(string name) => name.Equals(EarnXp, StringComparison.OrdinalIgnoreCase)
            ? jobRank.JobList.Any(job => job.Rank > 0 || job.Experience > 0)
            : !(IsOldCity(world) && JobChallenges.IsAfterOldCity(name)) && jobRank.CompletedJobChallengeList.Contains(name, StringComparer.OrdinalIgnoreCase);

        bool Running(string name) => IsOldCity(world) && JobChallenges.IsFirstVisit(name)
            || jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

        return [.. Unlocks.Value
            .Where(unlock => unlock.Condition.Length == 0 ? !unlock.Invert : ConditionTable.Holds(unlock.Condition, unlock.Invert, Done, Running, test => JobChallenges.HoldsHere(test, world, character)))
            .Select(unlock => unlock.Feature)];
    }

    public static void Refresh(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientFeatureUnlockComponent>(out var unlocks)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var features = For(connection.WorldManager.Info, jobRank, connection.CharacterId);
        var opened = features.Except(unlocks.UnlockedFeatures).ToList();
        var closed = unlocks.UnlockedFeatures.Except(features).ToList();

        if (opened.Count == 0 && closed.Count == 0)
            return;

        unlocks.UnlockedFeatures = features;
        Console.WriteLine($"[Features] unlocked {string.Join(", ", opened)}; locked {string.Join(", ", closed)}");
    }
}
