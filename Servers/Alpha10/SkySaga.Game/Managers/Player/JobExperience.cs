using System.Linq;
using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Managers.Player;

public static class JobExperience
{
    private const float KillXp = 15f;
    private const float PeacefulKillXp = 5f;
    private const float DiscoveryXp = 15f;

    private static float RankMultiplier(PlayerConnection connection)
        => connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            ? GrinderXpTable.RankMultiplier(JobTable.HudJob, jobRank.JobList.Find(job => job.Job.Equals(JobTable.HudJob, StringComparison.OrdinalIgnoreCase))?.Rank ?? 1) : 1f;

    private static float DifficultyMultiplier(IWorldManager world)
        => world.Info.IsAdventure
            ? GrinderXpTable.DifficultyMultiplier(MapSettings.AdventureOf(world.Definition.Spec), MapSettings.DifficultyOf(world.Definition.Spec)) : 1f;

    public static bool Grinder(PlayerConnection connection, string challengeName, uint? targetCrc = null, InventoryItemRef? itemSpec = null)
        => JobChallengeTable.TryGet(challengeName, out var challenge)
            && Award(connection, (uint)(Math.Max(1, challenge.GrinderXp) * RankMultiplier(connection)), challenge.Index, targetCrc, itemSpec);

    public static bool Harvested(PlayerConnection connection, uint itemCrc, int count, InventoryItemRef itemSpec)
        => GrinderXpTable.ForHarvesting(itemCrc) is > 0 and var each
            && JobChallengeTable.TryGet("Grinder_Harvest", out var challenge)
            && Award(connection, (uint)(each * count * RankMultiplier(connection) * DifficultyMultiplier(connection.WorldManager)), challenge.Index, itemSpec: itemSpec);

    public static void Discovered(PlayerConnection connection, int landmarkEntityId)
    {
        if (JobChallengeTable.TryGet("Grinder_DiscoverLandmark", out var challenge))
            Award(connection, (uint)(DiscoveryXp * RankMultiplier(connection)), challenge.Index, landmarkEntityId: landmarkEntityId);
    }

    public static void AdventureCompleted(PlayerConnection connection, float experience)
    {
        if (JobChallengeTable.TryGet("Grinder_CompleteAdventure", out var challenge))
            Award(connection, (uint)(experience * RankMultiplier(connection) * DifficultyMultiplier(connection.WorldManager)), challenge.Index);
    }

    public static void Killed(Entity creature, IReadOnlyCollection<PlayerConnection> killers)
    {
        if (!JobChallengeTable.TryGet("Grinder_Kill", out var challenge))
            return;

        var worth = creature.TextListParameter("taglist").Contains("aggressiveai", StringComparer.OrdinalIgnoreCase) ? KillXp : PeacefulKillXp;

        foreach (var killer in killers)
            Award(killer, (uint)Math.Max(1, worth * RankMultiplier(killer) * DifficultyMultiplier(killer.WorldManager) / killers.Count), challenge.Index,
                targetCrc: Util.ComputeCrc32(creature.Name));
    }

    public static bool Award(PlayerConnection connection, uint amount, int? jobChallengeIndex = null, uint? targetCrc = null, InventoryItemRef? itemSpec = null, string? playerName = null, int? landmarkEntityId = null)
    {
        if (amount == 0
            || !JobTable.TryGet(JobTable.HudJob, out var job)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || jobRank.AddExperience(job.Name, amount) is not var (before, after))
            return false;

        connection.Send(new XPGained
        {
            EntityId = connection.PlayerEntity.Id,
            Experience = amount,
            JobChallengeIndex = jobChallengeIndex,
            JobIndex = job.Index,
            TargetCrc = targetCrc,
            ItemSpec = itemSpec,
            PlayerName = playerName,
            LandmarkEntityId = landmarkEntityId
        });

        JobChallengeProgress.EarnedExperience(connection, amount);

        if (after.Rank > before.Rank && connection.CharacterId is { } character)
            foreach (var other in connection.PlayerConnectionManager.GetAllConnections().Where(other => other != connection && other.IsPlayerInitialized))
                other.Send(new DisplayPlayerJobRankUp { PlayerUuid = character, PlayerName = connection.CharacterName, JobId = Util.ComputeCrc32(job.Name), NewRank = after.Rank });

        connection.SaveState();

        Console.WriteLine($"[XP] +{amount} {job.Name}: rank {before.Rank} {before.Experience} -> rank {after.Rank} {after.Experience}");
        return true;
    }
}
