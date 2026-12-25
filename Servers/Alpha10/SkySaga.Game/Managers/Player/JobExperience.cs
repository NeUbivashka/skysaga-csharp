namespace SkySaga.Game.Managers.Player;

public static class JobExperience
{
    public const uint GrinderExperience = 1;

    public static bool Grinder(PlayerConnection connection, string challengeName, uint? targetCrc = null, InventoryItemRef? itemSpec = null)
        => JobChallengeTable.TryGet(challengeName, out var challenge)
            && Award(connection, Math.Max(GrinderExperience, (uint)challenge.GrinderXp), challenge.Index, targetCrc, itemSpec);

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
