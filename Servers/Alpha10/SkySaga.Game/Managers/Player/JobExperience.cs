using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Managers.Player;

public static class JobExperience
{
    public const uint GrinderExperience = 1;
    private const float KillXpPerRootHealth = 0.5f;

    public static bool Grinder(PlayerConnection connection, string challengeName, uint? targetCrc = null, InventoryItemRef? itemSpec = null)
        => JobChallengeTable.TryGet(challengeName, out var challenge)
            && Award(connection, Math.Max(GrinderExperience, (uint)challenge.GrinderXp), challenge.Index, targetCrc, itemSpec);

    public static bool Harvested(PlayerConnection connection, uint itemCrc, int count, InventoryItemRef itemSpec)
    {
        if (GrinderXpTable.ForHarvesting(itemCrc) is not (> 0 and var each)
            || !JobChallengeTable.TryGet("Grinder_Harvest", out var challenge)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return false;

        var rank = jobRank.JobList.Find(job => job.Job.Equals(JobTable.HudJob, StringComparison.OrdinalIgnoreCase))?.Rank ?? 1;
        var world = connection.WorldManager;
        var multiplier = GrinderXpTable.RankMultiplier(JobTable.HudJob, rank);

        if (world.Info.Kind == Data.Entities.WorldKind.Adventure)
            multiplier *= GrinderXpTable.DifficultyMultiplier(MapSettings.AdventureOf(world.Definition.Spec), MapSettings.DifficultyOf(world.Definition.Spec));

        return Award(connection, (uint)(each * count * multiplier), challenge.Index, itemSpec: itemSpec);
    }

    public static void Killed(Entity creature, IReadOnlyCollection<PlayerConnection> killers)
    {
        if (!creature.TryGetComponent<ClientHealthComponent>(out var health) || !JobChallengeTable.TryGet("Grinder_Kill", out var challenge))
            return;

        var each = Math.Max(1, (uint)MathF.Round(MathF.Sqrt(health.MaxHP) * KillXpPerRootHealth) / (uint)killers.Count);

        foreach (var killer in killers)
            Award(killer, each, challenge.Index, targetCrc: Util.ComputeCrc32(creature.Name));
    }

    public static bool Award(PlayerConnection connection, uint amount, int? jobChallengeIndex = null, uint? targetCrc = null, InventoryItemRef? itemSpec = null, string? playerName = null)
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
            PlayerName = playerName
        });

        connection.SaveState();

        Console.WriteLine($"[XP] +{amount} {job.Name}: rank {before.Rank} {before.Experience} -> rank {after.Rank} {after.Experience}");
        return true;
    }
}
