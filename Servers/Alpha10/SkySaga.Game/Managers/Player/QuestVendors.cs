using System.Linq;
using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Managers.Player;

public static class QuestVendors
{
    private static IEnumerable<(Entity Entity, QuestVendor Vendor)> In(IWorldManager world)
        => world.Info.Kind != Data.Entities.WorldKind.Adventure ? []
            : world.EntityManager.Entities.Select(entity => (entity, vendor: QuestVendorTable.Of(entity.Name, MapSettings.AdventureOf(world.Definition.Spec))))
                .Where(pair => pair.vendor is not null)
                .Select(pair => (pair.entity, pair.vendor!));

    public static bool ArePresent(IWorldManager world) => In(world).Any();

    private static AdventureState? StateOf(PlayerConnection connection)
        => connection.CharacterId is { } character ? connection.WorldManager.Landmarks.States.GetValueOrDefault(character) : null;

    public static void Entered(PlayerConnection connection, AdventureState state)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var supply = new Lazy<QuestSupply>(() => connection.WorldManager.Landmarks.Supply ??= QuestSupply.Of(connection.WorldManager));
        var size = MapSettings.MapSizeOf(connection.WorldManager.Definition.Spec);
        var biome = MapSettings.BiomeOf(connection.WorldManager.Definition.Spec);

        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Where(name => !QuestVendorTable.IsVendorQuest(name))];

        foreach (var (_, vendor) in In(connection.WorldManager).DistinctBy(pair => pair.Vendor.Name).ToList())
        {
            List<JobChallengeInfo> candidates = [.. vendor.Quests
                .Select(name => JobChallengeTable.TryGet(name, out var challenge) ? challenge : null)
                .OfType<JobChallengeInfo>()
                .Where(challenge => challenge.Weight > 0 && QuestVendorTable.IsForBiome(challenge.Name, biome)
                    && JobChallenges.IsDoable(challenge) && JobChallenges.Chain(challenge).All(link => JobChallengeProgress.IsPossibleHere(connection, link, supply)))];
            List<string> chosen = [];

            while (chosen.Count < QuestVendorTable.CountFor(vendor, size) && candidates.Count > 0)
            {
                var pick = JobChallenges.PickByWeight(candidates);
                chosen.Add(candidates[pick].Name);
                candidates.RemoveAt(pick);
            }

            state.Vendors[vendor.Entity] = chosen;
            Console.WriteLine($"[QuestVendor] {vendor.Entity} has for {connection.CharacterName}: {string.Join(", ", chosen)}");

            if (vendor.StartsByItself)
                foreach (var name in chosen)
                    if (JobChallengeTable.TryGet(name, out var intro))
                        JobChallenges.Start(connection, intro);
        }

        Publish(connection);
    }

    public static List<QuestOffer> OffersOf(PlayerConnection connection)
    {
        if (StateOf(connection) is not { } state || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return [];

        var taken = jobRank.ActiveJobChallengeList.Select(active => active.Name).Concat(jobRank.CompletedJobChallengeList).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. In(connection.WorldManager)
            .Where(pair => !pair.Vendor.StartsByItself && state.Vendors.ContainsKey(pair.Vendor.Entity))
            .Select(pair => new QuestOffer(pair.Entity.Id, [.. state.Vendors[pair.Vendor.Entity].Where(name => !taken.Contains(name))]))];
    }

    public static void Publish(PlayerConnection connection)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            jobRank.QuestsForEntityList = [.. JobChallenges.OffersFor(connection.WorldManager.EntityManager, jobRank.JobList), .. OffersOf(connection)];
    }

    public static bool Accept(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!OffersOf(connection).Any(offer => offer.Quests.Contains(challenge.Name, StringComparer.OrdinalIgnoreCase)))
            return false;

        JobChallenges.Start(connection, challenge);
        Publish(connection);
        return true;
    }

    public static void Finished(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (StateOf(connection) is not { } state || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        foreach (var (vendor, quests) in state.Vendors)
            if (quests.Contains(challenge.Name, StringComparer.OrdinalIgnoreCase)
                && quests.All(name => jobRank.CompletedJobChallengeList.Contains(name, StringComparer.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"[QuestVendor] {connection.CharacterName} finished everything for {vendor}");
                JobChallengeProgress.VendorHelped(connection, vendor);
            }
    }
}
