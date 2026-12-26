using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class IslandEngagements
{
    private const string PhotoOfPlayer = "HI_TakePhotoOfPlayer";
    private const string PhotoOfViewpoint = "HI_TakePhotoOfViewpoints";
    private const string WinRace = "HI_WinRace";
    private const string KillPlayer = "HI_PVPKill";
    private const string PromotedIsland = "HI_EngageWithPromotedIsland";
    private const string OrdinaryIsland = "HI_EngageWithNonPromotedIsland";

    private static readonly HashSet<string> Triggers = new([PhotoOfPlayer, PhotoOfViewpoint, WinRace, KillPlayer], StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<(Guid Character, Guid Island), DateTime> Promises = [];

    public static bool IsIslandQuest(string challenge) => challenge.StartsWith("HI_", StringComparison.OrdinalIgnoreCase);

    public static Guid? IslandOf(PlayerConnection connection, string challenge)
        => IsIslandQuest(challenge) ? connection.WorldManager.Info.PublishedOf : null;

    private static bool RewardAvailable(Guid characterId, Guid island)
        => !PublishStore.EngagementOf(island, characterId).Rewarded && PublishStore.Load(island) is { CopyId: not null, Promotions: > 0 };

    public static void Promise(Guid characterId, Guid island)
    {
        if (RewardAvailable(characterId, island))
            Promises[(characterId, island)] = DateTime.UtcNow.AddSeconds(IslandPublishingTable.Data.RewardPromisedSeconds);
    }

    private static bool IsPromised(Guid characterId, Guid island)
    {
        if (!Promises.TryGetValue((characterId, island), out var until))
            return false;

        if (DateTime.UtcNow < until)
            return true;

        Promises.Remove((characterId, island));
        return false;
    }

    public static void Entered(PlayerConnection connection, Guid characterId, Guid island)
    {
        var promised = IsPromised(characterId, island);

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
            aspects.HomeIslandEngagementRewardPromised = promised;

        var reward = promised || RewardAvailable(characterId, island);

        if (!reward && PublishStore.EngagementOf(island, characterId).Engaged)
            return;

        Start(connection, TriggerOf(connection.WorldManager, island));
        Start(connection, reward ? PromotedIsland : OrdinaryIsland);
    }

    private static string TriggerOf(IWorldManager world, Guid island)
        => (IslandActivity?)PublishStore.Load(island)?.Settings.Activity switch
        {
            IslandActivity.PVP => KillPlayer,
            IslandActivity.Race when world.Races.IsComplete => WinRace,
            IslandActivity.PhotoLandmark when world.EntityManager.Entities
                .Any(entity => entity.Name.Equals(IslandPublishingTable.Data.ViewpointEntity, StringComparison.OrdinalIgnoreCase)) => PhotoOfViewpoint,
            _ => PhotoOfPlayer
        };

    private static void Start(PlayerConnection connection, string name)
    {
        if (!JobChallengeTable.TryGet(name, out var challenge) || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Where(done => !done.Equals(name, StringComparison.OrdinalIgnoreCase))];
        JobChallenges.Start(connection, challenge);
    }

    private static void Drop(PlayerConnection connection, string name)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !active.Name.Equals(name, StringComparison.OrdinalIgnoreCase))];
    }

    public static void ChallengeFinished(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!Triggers.Contains(challenge.Name) || connection.CharacterId is not { } characterId
            || connection.WorldManager.Info is not { PublishedOf: { } island } info || info.IsOwnedBy(characterId))
            return;

        var (first, rewarded) = PublishStore.Engage(island, characterId, IsPromised(characterId, island));

        Promises.Remove((characterId, island));

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
            aspects.HomeIslandEngagementRewardPromised = false;

        Console.WriteLine($"[Engagement] {connection.CharacterName} completed {island}{(first ? ", first time" : "")}{(rewarded ? ", rewarded" : "")}.");

        Drop(connection, rewarded ? OrdinaryIsland : PromotedIsland);
        Start(connection, rewarded ? PromotedIsland : OrdinaryIsland);
        JobChallengeProgress.EngagedWithIsland(connection, first, rewarded);

        if (rewarded)
            Medals.EngagementRewarded(connection);
    }
}
