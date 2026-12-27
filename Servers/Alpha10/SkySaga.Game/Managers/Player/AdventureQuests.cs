using System.Linq;
using SkySaga.Game.Managers.World;

namespace SkySaga.Game.Managers.Player;

public static class AdventureQuests
{
    private static AdventurePlan? PlanOf(IWorldManager world)
        => world.Landmarks.All.Count == 0 ? null : AdventureQuestTable.PlanOf(MapSettings.AdventureOf(world.Definition.Spec));

    private static string? PrimaryQuestName(IWorldManager world) => EndGameTable.ForTemplate(world.Info.Template)?.Quest ?? PlanOf(world)?.Quest;

    public static uint? PrimaryQuest(IWorldManager world) => PrimaryQuestName(world) is { } quest ? Util.ComputeCrc32(quest) : null;

    public static void Entered(PlayerConnection connection)
    {
        if (connection.InsideLandmarks is not null)
            return;

        connection.InsideLandmarks = [];

        if (connection.CharacterId is not { } character || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var world = connection.WorldManager;

        JobChallengeProgress.EnteredWorld(connection);

        var plan = PlanOf(world);

        if (plan is null && !QuestVendors.ArePresent(world))
        {
            RemoveQuestItems(connection);

            if (world.Match is EndGameMatch { State: < EndGameState.Failed } dungeon && JobChallengeTable.TryGet(dungeon.Quest, out var objective))
                JobChallenges.Start(connection, objective);

            return;
        }

        if (world.Landmarks.States.TryGetValue(character, out var state))
        {
            jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Union(state.Done, StringComparer.OrdinalIgnoreCase)];

            foreach (var active in state.Active)
                Resume(connection, active);

            QuestVendors.Publish(connection);
            Console.WriteLine($"[AdventureQuest] {connection.CharacterName} resumes {string.Join(", ", state.Active.Select(active => active.Name))}");
            return;
        }

        world.Landmarks.States[character] = state = new AdventureState();
        Narratives.AdventureStarted(connection);
        RemoveQuestItems(connection);
        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Except(plan?.Steps ?? [], StringComparer.OrdinalIgnoreCase)];

        if (plan is not null && JobChallengeTable.TryGet(plan.Quest, out var first))
            JobChallenges.Start(connection, first);

        QuestVendors.Entered(connection, state);
    }

    private static void Resume(PlayerConnection connection, ActiveJobChallenge active)
    {
        JobChallenges.Resume(connection, active);

        if (JobChallengeTable.TryGet(active.Name, out var challenge) && active.Progress < challenge.Number)
            PrepareChests(connection, challenge, resumed: true);
    }

    public static void Tick(PlayerConnection connection)
    {
        if (connection.InsideLandmarks is not null && connection.CharacterId is { } character && connection.WorldManager.Landmarks.States.TryGetValue(character, out var state)
            && connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
        {
            state.Active = [.. jobRank.ActiveJobChallengeList.Where(active => AdventureQuestTable.IsAdventureQuest(active.Name))];
            state.Done = [.. jobRank.CompletedJobChallengeList.Where(AdventureQuestTable.IsAdventureQuest)];
        }
    }

    private static void RemoveQuestItems(PlayerConnection connection)
        => InventoryItems.RemoveWhere(connection, AdventureQuestTable.IsQuestItem);

    public static void Started(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!AdventureQuestTable.IsAdventureQuest(challenge.Name))
            return;

        PrepareChests(connection, challenge);

        if (challenge.Action == JobChallengeProgress.DiscoverLandmark)
            foreach (var landmark in connection.InsideLandmarks ?? [])
                JobChallengeProgress.LandmarkEntered(connection, landmark, first: false);
    }

    public static void PrepareChests(PlayerConnection connection, JobChallengeInfo challenge, bool resumed = false)
    {
        if (connection.CharacterId is not { } character)
            return;

        var world = connection.WorldManager;

        foreach (var id in world.Landmarks.EntitiesOf(challenge.Name))
        {
            if (!world.EntityManager.TryGetEntity(id, out var chest))
                continue;

            var unlocked = false;

            if (chest.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store))
            {
                unlocked = resumed && store.IsEmptyFor(character);
                store.SetFullFor(character);
            }

            if (!unlocked && JobChallengeProgress.KeyOf(challenge) is { } key && chest.TryGetComponent<ClientInteractionComponent>(out var interaction))
                interaction.RequireKey(character, key.Item, key.IsConsumed);
        }
    }

    public static void Moved(PlayerConnection connection, Vector3 position)
    {
        var landmarks = connection.WorldManager.Landmarks.All;

        if (landmarks.Count == 0 || connection.InsideLandmarks is not { } before)
            return;

        List<Landmark> inside = [.. landmarks.Where(landmark => landmark.Contains(position))];

        if (inside.SequenceEqual(before))
            return;

        List<Landmark> entered = [.. inside.Except(before)];
        connection.InsideLandmarks = inside;

        if (connection.PlayerEntity.TryGetComponent<ClientDynamicLandmarkLinkComponent>(out var link))
            link.LandmarkEntityIdList = [.. inside.Select(landmark => landmark.Entity.Id)];

        foreach (var landmark in entered)
            Discover(connection, landmark);
    }

    private static void Discover(PlayerConnection connection, Landmark landmark)
    {
        var first = landmark.Entity.TryGetComponent<ClientLandmarkComponent>(out var component) && component.Discover(connection.PlayerEntity.Id);

        Console.WriteLine($"[Landmark] {connection.CharacterName} entered {landmark.Name}{(first ? " for the first time" : "")}");

        if (first && component!.LandmarkType != LandmarkType.Hidden && connection.WorldManager.Info.Kind == SkySaga.Data.Entities.WorldKind.Adventure)
            JobExperience.Discovered(connection, landmark.Entity.Id);

        JobChallengeProgress.LandmarkEntered(connection, landmark, first);
    }

    private static bool EndsWith(string quest, JobChallengeInfo finished)
    {
        HashSet<string> seen = [];

        while (JobChallengeTable.TryGet(quest, out var link) && seen.Add(link.Name))
        {
            if (link.Name == finished.Name)
                return true;

            quest = link.Next;
        }

        return false;
    }

    public static void Finished(PlayerConnection connection, JobChallengeInfo challenge)
    {
        var world = connection.WorldManager;

        if (challenge.Next.Length > 0 || PlanOf(world) is not { } plan || !EndsWith(plan.Quest, challenge))
            return;

        if (connection.CharacterId is not { } character || !world.Landmarks.States.TryGetValue(character, out var state) || state.Completed)
            return;

        state.Completed = true;

        JobChallengeProgress.AdventureCompleted(connection);
        JobExperience.AdventureCompleted(connection, AdventureQuestTable.CompletionXp(MapSettings.BiomeOf(world.Definition.Spec)));

        Console.WriteLine($"[AdventureQuest] {connection.CharacterName} completed {MapSettings.AdventureOf(world.Definition.Spec)}");
    }
}
