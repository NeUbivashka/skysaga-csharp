using System.Linq;

namespace SkySaga.Game.Managers.Player;

public static class JobChallenges
{
    private const string TutorialJob = "Tutorial";
    private const string FirstVisitPrefix = "Atlas_Enter";
    private static readonly string[] TutorialPrefixes = ["FTUE", "Explorer_Tut_", FirstVisitPrefix];
    private const string OldCityPrefix = "OldCity_";
    private static readonly string[] OldCityPrefixes = [OldCityPrefix, "FTUECOFL_"];
    private const string SettlerBranch = "Settler";
    private const string OldCityStart = "OldCity_WatchSequence_Arrive";
    private static readonly string[] OldCityNarratives = ["Narrative_OLDCITY", "Narrative_FTUECOFL"];

    public static List<string> TutorialCompleted()
        => [.. JobChallengeTable.All.Where(IsTutorial).Select(challenge => challenge.Name)];

    private static bool IsTutorial(JobChallengeInfo challenge)
        => challenge.Job == TutorialJob || TutorialPrefixes.Any(prefix => challenge.Name.StartsWith(prefix, StringComparison.Ordinal));

    public static bool IsFirstVisit(string name) => name.StartsWith(FirstVisitPrefix, StringComparison.OrdinalIgnoreCase);

    public static List<string> FirstVisits() => [.. JobChallengeTable.All.Select(challenge => challenge.Name).Where(IsFirstVisit)];

    private static readonly Lazy<List<string>> Tutorial = new(TutorialCompleted);

    public static bool IsInTutorial(IReadOnlyCollection<string> completed)
        => Tutorial.Value.Except(completed, StringComparer.OrdinalIgnoreCase).Any();

    public static bool IsInOldCity(string name) => name.StartsWith(OldCityPrefix, StringComparison.OrdinalIgnoreCase);

    public static bool IsAfterOldCity(string name) => !name.StartsWith(OldCityPrefix, StringComparison.OrdinalIgnoreCase) && JobChallengeTable.TryGet(name, out var challenge) && IsTutorial(challenge);

    public static bool IsOffered(JobChallengeInfo challenge, JobInfo job, IReadOnlyDictionary<string, byte> ranks, ISet<string> done, ISet<string> running, bool master)
        => challenge.Dailies && challenge.Master == master && challenge.InQuestLog
           && challenge.Job == job.Name
           && IsDoable(challenge)
           && challenge.Events.Count == 0 != challenge.EventsInvert
           && IsUnlocked(challenge, ranks, done, running)
           && !running.Contains(challenge.Name)
           && !done.Contains(challenge.Name)
           && ConditionTable.Holds(challenge.Condition, challenge.ConditionInvert, done.Contains, running.Contains);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Doable = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsDoable(JobChallengeInfo first)
    {
        if (Doable.TryGetValue(first.Name, out var known))
            return known;

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        bool AreAllSupported(JobChallengeInfo link)
            => !seen.Add(link.Name) || JobChallengeProgress.IsSupported(link) && ChildQuests(link).All(AreAllSupported)
                && (!JobChallengeTable.TryGet(link.Next, out var next) || AreAllSupported(next));

        return Doable[first.Name] = AreAllSupported(first);
    }

    private static bool IsUnlocked(JobChallengeInfo challenge, IReadOnlyDictionary<string, byte> ranks, ISet<string> done, ISet<string> running)
    {
        if (!ConditionTable.Holds(challenge.UnlockCondition, challenge.UnlockConditionInvert, done.Contains, running.Contains))
            return false;

        if (challenge.UnlockChallenge.Length > 0 && !done.Contains(challenge.UnlockChallenge))
            return false;

        if (challenge.LockChallenge.Length > 0 && done.Contains(challenge.LockChallenge))
            return false;

        if (challenge.UnlockJob.Length == 0)
            return true;

        return IsRankInRange(challenge, ranks.GetValueOrDefault(challenge.UnlockJob)) || IsRankInRange(challenge, ranks.GetValueOrDefault(JobTable.HudJob));
    }

    private static bool IsRankInRange(JobChallengeInfo challenge, int rank)
        => rank >= challenge.UnlockRank && rank < (long)challenge.UnlockRank + challenge.UnlockRankRange;

    public static List<string> RollDailies(JobInfo job, IReadOnlyDictionary<string, byte> ranks, IReadOnlyCollection<string> completed, IReadOnlyCollection<ActiveJobChallenge> active, bool master)
    {
        if (job.Hidden || job.Faction != job.Name)
            return [];

        var done = new HashSet<string>(completed, StringComparer.OrdinalIgnoreCase);
        var running = new HashSet<string>(active.Select(challenge => challenge.Name), StringComparer.OrdinalIgnoreCase);

        var candidates = JobChallengeTable.All
            .Where(challenge => challenge.Weight > 0 && IsOffered(challenge, job, ranks, done, running, master))
            .ToList();

        List<string> rolled = [];

        while (rolled.Count < job.ActiveChallenges && candidates.Count > 0)
        {
            var index = PickByWeight(candidates);

            rolled.Add(candidates[index].Name);
            candidates.RemoveAt(index);
        }

        return rolled;
    }

    public static int PickByWeight(IReadOnlyList<JobChallengeInfo> candidates)
    {
        var pick = Random.Shared.Next(candidates.Sum(challenge => challenge.Weight));
        var index = 0;

        while (pick >= candidates[index].Weight)
            pick -= candidates[index++].Weight;

        return index;
    }

    public static List<string> KeepOffered(JobInfo job, IReadOnlyList<string> offers, IReadOnlyDictionary<string, byte> ranks, IReadOnlyCollection<string> completed, IReadOnlyCollection<ActiveJobChallenge> active, bool master)
    {
        var done = new HashSet<string>(completed, StringComparer.OrdinalIgnoreCase);
        var running = new HashSet<string>(active.Select(challenge => challenge.Name), StringComparer.OrdinalIgnoreCase);

        return [.. offers.Where(name => JobChallengeTable.TryGet(name, out var challenge) && IsOffered(challenge, job, ranks, done, running, master))];
    }

    public static List<string> ResetDailies(IReadOnlyList<string> completed)
        => [.. completed.Where(name => !JobChallengeTable.TryGet(name, out var challenge) || !(challenge.Dailies && challenge.Reactivate || challenge.AutoReactivates))];

    public static uint RefreshIndex(DateTime utcNow) => (uint)(utcNow.Date - DateTime.UnixEpoch).TotalDays;

    public static JobChallengeRefresh RefreshData(uint lastRefreshIndex)
    {
        var now = DateTime.UtcNow;
        var untilNext = now.Date.AddDays(1) - now;

        return new JobChallengeRefresh(RakNet.RakNet.GetTime() + (ulong)untilNext.TotalMilliseconds, lastRefreshIndex, RefreshIndex(now));
    }

    public static void RefreshIfDue(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || jobRank.JobList.Count == 0
            || jobRank.NormalJobChallengeRefreshData.ActiveRefreshIndex == RefreshIndex(DateTime.UtcNow))
            return;

        var ranks = jobRank.JobList.ToDictionary(job => job.Job, job => job.Rank, StringComparer.OrdinalIgnoreCase);
        var completed = jobRank.CompletedJobChallengeList = ResetDailies(jobRank.CompletedJobChallengeList);
        var active = jobRank.ActiveJobChallengeList;

        jobRank.JobList = [.. jobRank.JobList.Select(job => JobTable.TryGet(job.Job, out var info)
            ? job with { NormalAvailable = RollDailies(info, ranks, completed, active, false), MasterAvailable = RollDailies(info, ranks, completed, active, true) }
            : job)];
        QuestVendors.Publish(connection);

        var lastIndex = jobRank.NormalJobChallengeRefreshData.ActiveRefreshIndex;
        jobRank.NormalJobChallengeRefreshData = RefreshData(lastIndex);
        jobRank.MasterJobChallengeRefreshData = RefreshData(lastIndex);
        StartAutomatic(connection);
        connection.SaveState();
        connection.Send(AdventureRotation.Current());

        Console.WriteLine($"[Challenge] daily quests refreshed (day {jobRank.NormalJobChallengeRefreshData.ActiveRefreshIndex})");
    }

    private const string DailyFactionQuests = "dailyfactionquests";
    private const string HardDailyFactionQuests = "harddailyfactionquests";
    private const string MasterUnlock = "Condition_AtLeastOneBiomeMasterySigil";

    private static bool IsVendor(Entity entity, string kind) => kind.Equals(entity.TextParameter("questvendorcomponentdata"), StringComparison.OrdinalIgnoreCase);

    public static List<QuestOffer> OffersFor(IMapEntityManager entityManager, IReadOnlyList<JobProgress> jobs)
        => [.. entityManager.Entities
            .Where(entity => IsVendor(entity, DailyFactionQuests) || IsVendor(entity, HardDailyFactionQuests))
            .Select(entity => (entity, job: jobs.FirstOrDefault(job => JobTable.TryGet(job.Job, out var info)
                && info.Faction.Equals(entity.TextParameter("faction"), StringComparison.OrdinalIgnoreCase)
                && info.Faction == info.Name)))
            .Where(pair => pair.job is not null)
            .Select(pair => new QuestOffer(pair.entity.Id, [.. IsVendor(pair.entity, HardDailyFactionQuests) ? pair.job!.MasterAvailable : pair.job!.NormalAvailable]))];

    public static List<TodoTask> TodoTasksFor(IReadOnlyList<ActiveJobChallenge> active, IReadOnlyDictionary<string, ulong> timestamps)
        => [.. active
            .Where(challenge => JobChallengeTable.TryGet(challenge.Name, out var info) && info.InQuestLog)
            .Select((challenge, index) => new TodoTask((byte)index, challenge.Name,
                JobChallengeTable.TryGet(challenge.Name, out var info) && challenge.Progress >= info.Number,
                timestamps.GetValueOrDefault(challenge.Name)))];

    public static bool SetTodoTimestamp(PlayerConnection connection, byte taskId, ulong timestamp)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            return false;

        var index = todoList.TodoTaskList.FindIndex(task => task.Id == taskId);

        if (index < 0)
            return false;

        List<TodoTask> tasks = [.. todoList.TodoTaskList];
        tasks[index] = tasks[index] with { Timestamp = timestamp };
        todoList.TodoTaskList = tasks;
        connection.SaveState();

        Console.WriteLine($"[Todo] task {taskId} ({tasks[index].JobChallenge}) timestamp {timestamp}");
        return true;
    }

    private static List<TodoTask> AddTodoTask(PlayerConnection connection, IReadOnlyList<TodoTask> tasks, JobChallengeInfo challenge)
    {
        if (!challenge.InQuestLog || tasks.Any(task => task.JobChallenge.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)))
            return [.. tasks];

        var id = Enumerable.Range(0, 256).First(candidate => tasks.All(task => task.Id != candidate));
        var tracked = !(connection.PlayerEntity.TryGetComponent<ClientSettingsComponent>(out var settings) && settings.DisableAutoQuestTracking);
        return [.. tasks, new TodoTask((byte)id, challenge.Name, false, tracked ? (ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0)];
    }

    public static bool Activate(PlayerConnection connection, uint challengeCrc)
    {
        if (!JobChallengeTable.TryGet(challengeCrc, out var challenge)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return false;

        if (QuestVendors.Accept(connection, challenge))
            return true;

        var jobIndex = jobRank.JobList.FindIndex(job => (challenge.Master ? job.MasterAvailable : job.NormalAvailable).Contains(challenge.Name, StringComparer.OrdinalIgnoreCase));

        if (jobIndex < 0 || challenge.Master && !Holds(jobRank, MasterUnlock) || jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)))
            return false;

        List<string> Without(List<string> offers) => [.. offers.Where(name => !name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))];

        List<JobProgress> jobs = [.. jobRank.JobList];
        jobs[jobIndex] = jobs[jobIndex] with
        {
            NormalAvailable = Without(jobs[jobIndex].NormalAvailable),
            MasterAvailable = Without(jobs[jobIndex].MasterAvailable)
        };

        jobRank.JobList = jobs;
        QuestVendors.Publish(connection);

        Start(connection, challenge);
        return true;
    }

    public static bool Holds(PlayerConnection connection, string condition)
        => connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) && Holds(jobRank, condition, test => HoldsHere(test, connection.WorldManager.Info, connection.CharacterId));

    private static bool Holds(ClientJobRankComponent jobRank, string condition, Func<ConditionInfo, bool?>? world = null)
        => ConditionTable.Holds(condition, false,
            name => jobRank.CompletedJobChallengeList.Contains(name, StringComparer.OrdinalIgnoreCase),
            name => jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(name, StringComparison.OrdinalIgnoreCase)), world);

    public static bool? HoldsHere(ConditionInfo condition, World.WorldInfo info, Guid? character) => condition.Test switch
    {
        "GameModeIs" => info.GameMode.ToString() == condition.GameMode,
        "IsServerOwner" => character is { } self && info.IsOwnedBy(self),
        "IsOnPublishedIsland" => info.IsCopy,
        _ => null
    };

    private const string MasteryPrefix = "QC_";
    private const string ForestMastery = "QC_ForestMastery_";
    private const string ForestMasteryStart = "QC_ForestMastery_Step01_A_Enter";

    public static bool IsMastery(string name) => name.StartsWith(MasteryPrefix, StringComparison.Ordinal) && name.Contains("Mastery_", StringComparison.Ordinal);

    public static void StartForestMastery(PlayerConnection connection)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            && !IsInTutorial(jobRank.CompletedJobChallengeList)
            && !jobRank.ActiveJobChallengeList.Select(active => active.Name).Concat(jobRank.CompletedJobChallengeList)
                .Any(name => name.StartsWith(ForestMastery, StringComparison.OrdinalIgnoreCase))
            && JobChallengeTable.TryGet(ForestMasteryStart, out var start))
            Start(connection, start);
    }

    private const string TestPrefix = "TS_";
    private static readonly Dictionary<string, string> StoryChains = new(StringComparer.OrdinalIgnoreCase)
    {
        ["QC_UGCBasics_Step01"] = "Condition_FTUE_EnteredHomeIsland",
        ["QC_SecondHome_00"] = "Condition_FTUE_EnteredHomeIsland",
        ["QC_RaceIsland_00"] = "Condition_FTUE_EnteredHomeIsland",
        ["QC_Decorator_00"] = "Condition_FTUE_Devicecrafting_Complete"
    };

    public static void StartAutomatic(PlayerConnection connection)
    {
        if (connection.WorldManager.Info.Kind is Data.Entities.WorldKind.Ftue or Data.Entities.WorldKind.CharacterCreation
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        foreach (var challenge in JobChallengeTable.All.Where(challenge => (challenge.AutoActivate || StoryChains.ContainsKey(challenge.Name))
            && !IsOldCity(challenge.Name) && !challenge.Name.StartsWith(TestPrefix, StringComparison.Ordinal) && IsDoable(challenge)).ToList())
        {
            var done = new HashSet<string>(jobRank.CompletedJobChallengeList, StringComparer.OrdinalIgnoreCase);
            var running = new HashSet<string>(jobRank.ActiveJobChallengeList.Select(active => active.Name), StringComparer.OrdinalIgnoreCase);
            var ranks = jobRank.JobList.ToDictionary(job => job.Job, job => job.Rank, StringComparer.OrdinalIgnoreCase);

            if (!done.Contains(challenge.Name)
                && !Chain(challenge).Any(link => running.Contains(link.Name))
                && IsUnlocked(challenge, ranks, done, running)
                && (!StoryChains.TryGetValue(challenge.Name, out var opened) || Holds(jobRank, opened))
                && (!IsTutorial(challenge) || ConditionTable.Holds(challenge.Condition, challenge.ConditionInvert, done.Contains, running.Contains))
                && (challenge.RecipeKnowledge != "JustForResource" || JobChallengeProgress.KnowsRecipeOf(connection, challenge)))
                Start(connection, challenge);
        }
    }

    public static void DropLocked(PlayerConnection connection, JobChallengeInfo finished)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        bool IsLocked(string name) => JobChallengeTable.TryGet(name, out var challenge) && challenge.Name != finished.Name
            && challenge.LockChallenge.Equals(finished.Name, StringComparison.OrdinalIgnoreCase);

        HashSet<string> dropped = new(jobRank.ActiveJobChallengeList.Select(active => active.Name).Where(IsLocked)
            .SelectMany(name => { JobChallengeTable.TryGet(name, out var challenge); return ChildQuests(challenge).Select(child => child.Name).Prepend(name); }), StringComparer.OrdinalIgnoreCase);

        if (dropped.Count == 0)
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !dropped.Contains(active.Name))];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !dropped.Contains(task.JobChallenge))];

        Console.WriteLine($"[Challenge] {finished.Name} locks {string.Join(", ", dropped)}");
    }

    public static void Restart(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) || !JobChallengeTable.TryGet(challenge.ResetTo, out var first))
            return;

        bool IsLink(string name) => name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase) || name.Equals(first.Name, StringComparison.OrdinalIgnoreCase);

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !IsLink(active.Name))];
        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Where(name => !IsLink(name))];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !IsLink(task.JobChallenge))];

        Console.WriteLine($"[Challenge] {challenge.Name} was left, back to {first.Name}");
        Start(connection, first);
    }

    public const string OldCityComplete = "OldCity_Complete";

    public static bool IsOldCity(string name) => OldCityPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    public static bool IsOldCityNarrative(string name) => OldCityNarratives.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    public static bool IsOldCityEnd(JobChallengeInfo challenge) => challenge.Name == OldCityComplete;

    private static IEnumerable<JobChallengeInfo> ChildQuests(JobChallengeInfo parent)
        => parent.Params.TryGetProperty("SpecificQuests", out var quests)
            ? quests.EnumerateArray()
                .Select(quest => quest.GetProperty("Quest").GetString() ?? "")
                .Where(name => JobChallengeTable.TryGet(name, out _))
                .Select(name => { JobChallengeTable.TryGet(name, out var child); return child; })
                .ToList()
            : [];

    public static void StartUnlockedBy(PlayerConnection connection, JobChallengeInfo finished)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) && IsInTutorial(jobRank.CompletedJobChallengeList)
            || JobChallengeTable.All.Any(challenge => (challenge.AutoActivate || StoryChains.ContainsKey(challenge.Name))
            && challenge.UnlockChallenge.Equals(finished.Name, StringComparison.OrdinalIgnoreCase)))
            StartAutomatic(connection);
    }

    public static void ChainFinished(PlayerConnection connection, JobChallengeInfo finished)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        foreach (var active in jobRank.ActiveJobChallengeList.ToList())
        {
            if (!JobChallengeTable.TryGet(active.Name, out var parent) || parent.Action != "CompleteQuest")
                continue;

            List<string> ends = [.. ChildQuests(parent).Select(EndOfChain)];

            if (ends.Contains(finished.Name) && ends.All(end => jobRank.CompletedJobChallengeList.Contains(end, StringComparer.OrdinalIgnoreCase)))
                JobChallengeProgress.Finish(connection, parent);
        }
    }

    private static string EndOfChain(JobChallengeInfo link) => Chain(link).Last().Name;

    public static IEnumerable<JobChallengeInfo> Chain(JobChallengeInfo link)
    {
        HashSet<string> seen = [link.Name];
        yield return link;

        while (JobChallengeTable.TryGet(link.Next, out var following) && seen.Add(following.Name))
            yield return link = following;
    }

    public static void Resume(PlayerConnection connection, ActiveJobChallenge saved)
    {
        if (!JobChallengeTable.TryGet(saved.Name, out var challenge)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(saved.Name, StringComparison.OrdinalIgnoreCase)))
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList, saved];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. AddTodoTask(connection, todoList.TodoTaskList, challenge)
                .Select(task => task.JobChallenge == challenge.Name ? task with { Complete = saved.Progress >= challenge.Number } : task)];
    }

    public static void StartUnlockedOldCity(PlayerConnection connection, JobChallengeInfo? finished)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || (finished is not null && !IsOldCity(finished.Name)))
            return;

        bool Done(string name) => jobRank.CompletedJobChallengeList.Contains(name, StringComparer.OrdinalIgnoreCase);

        foreach (var challenge in JobChallengeTable.All.Where(challenge => challenge.AutoActivate
            && (challenge.Name.StartsWith(OldCityPrefix, StringComparison.Ordinal) || challenge.Action == "CompleteFullScreenVideo")
            && !JobChallengeTable.All.Any(other => other.Next.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))
            && !Done(challenge.Name)
            && (challenge.UnlockChallenge.Length == 0 || Done(challenge.UnlockChallenge))
            && (challenge.LockChallenge.Length == 0 || !Done(challenge.LockChallenge))).ToList())
            Start(connection, challenge);
    }

    public static void FinishOldCity(PlayerConnection connection, bool skipped = false)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) || connection.CharacterId is not { } characterId)
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !IsOldCity(active.Name))];
        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Union(skipped ? Tutorial.Value.Where(name => IsInOldCity(name) && !name.Contains(SettlerBranch, StringComparison.Ordinal)) : [OldCityComplete], StringComparer.OrdinalIgnoreCase)];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !IsOldCity(task.JobChallenge))];

        if (JobChallengeTable.TryGet(OldCityComplete, out var end) && JobChallengeTable.TryGet(end.Next, out var next))
            Start(connection, next);

        connection.SaveState();
        Database.WorldStore.CompleteFtue(characterId);
        Console.WriteLine("[Challenge] the Old City is finished, the client asks for the next world itself");
    }

    public static void RestartOldCity(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        InventoryItems.RemoveWhere(connection, FtueScript.IsTutorialItem);
        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !IsOldCity(active.Name))];
        jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList.Where(name => !IsOldCity(name))];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !IsOldCity(task.JobChallenge))];

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerNarrativeComponent>(out var narratives))
            narratives.NarrativesCompleted = [.. narratives.NarrativesCompleted.Where(name => !IsOldCityNarrative(name))];

        if (JobChallengeTable.TryGet(OldCityStart, out var start))
            Start(connection, start);

        if (connection.PlayerEntity.TryGetComponent<ClientKnowledgeComponent>(out var knowledge))
            knowledge.ResourceKnowledgeList = [];

        SystemFriends.Refresh(connection);
        StartUnlockedOldCity(connection, null);
        connection.SaveState();
    }

    public static void Start(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)))
            return;

        if ((IsTutorial(challenge) || IsOldCity(challenge.Name) || IsMastery(challenge.Name) || challenge.AutoActivate) && jobRank.CompletedJobChallengeList.Contains(challenge.Name, StringComparer.OrdinalIgnoreCase))
            return;

        if (challenge.LockChallenge.Length > 0 && !challenge.LockChallenge.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)
            && jobRank.CompletedJobChallengeList.Contains(challenge.LockChallenge, StringComparer.OrdinalIgnoreCase))
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList, new ActiveJobChallenge(challenge.Name, 0)
        {
            Subjects = challenge.Action == JobChallengeProgress.MakeAFriend && connection.CharacterId is { } self
                ? [.. Database.PublishStore.FriendsOf(self).Select(friend => friend.ToString())] : []
        }];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = AddTodoTask(connection, todoList.TodoTaskList, challenge);

        Features.Refresh(connection);
        SystemFriends.Refresh(connection);
        Narratives.QuestStarted(connection, challenge);
        connection.SaveState();

        Console.WriteLine($"[Challenge] {challenge.Name} activated ({challenge.Action} x{challenge.Number}, {challenge.Xp} XP)");

        if (challenge.Action == "CompleteQuest")
            foreach (var quest in ChildQuests(challenge))
                Start(connection, quest);

        if (challenge.Action == JobChallengeProgress.Possess)
            JobChallengeProgress.InventoryChanged(connection);

        if (challenge.Action is JobChallengeProgress.IslandVisits or JobChallengeProgress.IslandLikes)
            IslandPublishing.CountExisting(connection);

        if (challenge.Action == JobChallengeProgress.PhotoLikes && connection.CharacterId is { } owner)
            Database.PhotoStore.TakeUnseenLikes(owner);

        JobChallengeProgress.RecipesChanged(connection);
        AdventureQuests.Started(connection, challenge);
        FtueScript.Run(connection, challenge.OnActivated.Where(FtueScript.Knows));
    }
}
