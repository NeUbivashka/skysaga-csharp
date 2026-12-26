using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class IslandRewardTrack
{
    private static readonly uint HardCurrency = Util.ComputeCrc32("SkySagaHardCurrency");

    private static IslandPublishingData Data => IslandPublishingTable.Data;

    public static void Refresh(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !JobChallengeTable.TryGet(Data.RewardTrack, out var track))
            return;

        jobRank.ActiveRewardTrackList = [.. PublishStore.OwnedBy(characterId)
            .Where(island => island.CopyId is not null && island.RewardStage < Data.Stages.Count)
            .Select(island => new ActiveRewardTrack(track.Name, track.Index, island.WorldId, (uint)island.RewardStage,
                (uint)Math.Min(island.RewardProgress, Data.Stages[island.RewardStage].Required)))];
    }

    private static PublishedView? Find(PlayerConnection connection, int challenge, Guid? island)
    {
        if (connection.IsPlayerInitialized && connection.CharacterId is { } characterId
            && JobChallengeTable.TryGet(Data.RewardTrack, out var track) && track.Index == challenge
            && PublishStore.OwnedBy(characterId).Find(own => own.WorldId == island) is { CopyId: not null } published
            && published.RewardStage < Data.Stages.Count)
            return published;

        Console.WriteLine($"[RewardTrack] {connection.CharacterName} has no reward track {challenge} for {island}");
        return null;
    }

    public static void Buy(PlayerConnection connection, int challenge, Guid? island)
    {
        if (Find(connection, challenge, island) is not { } published)
            return;

        var required = Data.Stages[published.RewardStage].Required;
        var cost = (int)MathF.Ceiling((required - published.RewardProgress) / Data.ProgressForOneHardCurrency);

        if (cost <= 0)
            return;

        if (!connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet) || wallet.Balance(HardCurrency) < cost)
        {
            Console.WriteLine($"[RewardTrack] {connection.CharacterName} cannot pay {cost} for stage {published.RewardStage}");
            return;
        }

        PublishStore.SetRewardTrack(published.WorldId, published.RewardStage, required);
        wallet.Add(HardCurrency, -cost);
        connection.SaveState();
        Refresh(connection);
        Console.WriteLine($"[RewardTrack] {connection.CharacterName} bought stage {published.RewardStage} of {published.WorldId} for {cost}.");
    }

    public static void Claim(PlayerConnection connection, int challenge, Guid? island)
    {
        if (Find(connection, challenge, island) is not { } published)
            return;

        var stage = Data.Stages[published.RewardStage];

        if (published.RewardProgress < stage.Required)
        {
            Refresh(connection);
            Console.WriteLine($"[RewardTrack] stage {published.RewardStage} of {published.WorldId} not claimed: {published.RewardProgress}/{stage.Required}");
            return;
        }

        if (!Mailbox.SendReward(connection, stage.Mail, islandId: published.WorldId))
            return;

        var next = published.RewardStage + 1;

        if (next >= Data.Stages.Count && Data.RepeatFinalStage)
            next = Data.Stages.Count - 1;

        PublishStore.SetRewardTrack(published.WorldId, next, published.RewardProgress - stage.Required);
        Refresh(connection);
        Console.WriteLine($"[RewardTrack] {connection.CharacterName} claimed stage {published.RewardStage} of {published.WorldId}.");
        JobChallengeProgress.RewardTrackStage(connection, Data.RewardTrack);
        Medals.MilestoneReached(connection);
    }
}
