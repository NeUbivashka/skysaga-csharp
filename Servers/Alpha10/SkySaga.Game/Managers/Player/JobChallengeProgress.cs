using System.Linq;
using System.Text.Json;

namespace SkySaga.Game.Managers.Player;

public sealed record PlayerKill(string Victim, uint? WeaponCrc, bool Falling, bool IsFirstOfRound, bool IsRevenge, bool CarriedFlag);

public static class JobChallengeProgress
{
    private const string BuildOffArena = "PVP_Build_Off_Arena";

    public const string Kill = "Kill";
    public const string Equip = "Equip";
    public const string Harvest = "Harvest";
    public const string Possess = "Possess";
    public const string IslandVisits = "IslandVisits";
    public const string IslandLikes = "GetIslandLike";
    public const string FindChest = "FindChest";

    public static readonly IReadOnlySet<string> SupportedActions = new HashSet<string>([Kill, Equip, Harvest, Possess, IslandVisits, IslandLikes, FindChest], StringComparer.OrdinalIgnoreCase);

    public static void Killed(PlayerConnection connection, Entity target, uint? weaponCrc, bool inOneHit)
        => Advance(connection, Kill, challenge => KillMatches(challenge.Params, target, weaponCrc, inOneHit), 1);

    public static void Watched(PlayerConnection connection, string sequence)
        => Advance(connection, "WatchAnimatedSequence", challenge => Text(challenge.Params, "AnimatedSequence") == sequence, 1);

    public static void NarrativeListCompleted(PlayerConnection connection, string list)
        => Advance(connection, "CompleteNarrative", challenge => Text(Property(Property(challenge.Params, "EntityNarrativeListData"), "NarrativeListParams"), "NarrativeList") == list, 1);

    public static void EnteredArea(PlayerConnection connection, string area)
        => Advance(connection, "EnterEntityProximityArea", challenge => Text(challenge.Params, "ProximityComponentData") == area, 1);

    public static void Placed(PlayerConnection connection, string entity)
        => Advance(connection, "Place", challenge => Text(challenge.Params, "PlaceInEntity") == entity, 1);

    public static void UsedGauntlet(PlayerConnection connection, string mode, int size)
        => Advance(connection, "UseVoxelCreationTool", challenge => Text(challenge.Params, "Mode") == mode && size >= Number(challenge.Params, "Size"), 1);

    public static void PlacedItem(PlayerConnection connection, uint itemCrc)
    {
        if (connection.WorldManager.Match is SkySaga.Game.Managers.World.BuildOffMatch)
            Advance(connection, "Place", challenge => challenge.Adventure == BuildOffArena && ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc), 1);
    }

    public static void BuildOffCompleted(PlayerConnection connection, int rank)
    {
        Advance(connection, "BuildOff", challenge => (int)Number(challenge.Params, "RankRequired") is var required && (required == 0 || rank <= required), 1);
        Advance(connection, "PvPMatchOrRoundEnd", challenge => Text(challenge.Params, "EndType") == "Match" && Text(challenge.Params, "GameMode") == GameQueueTable.BuildOff, 1);
    }

    public static void PlayerKilled(PlayerConnection connection, PlayerKill kill, bool isAssist)
    {
        if (isAssist)
            Advance(connection, "KillAssist", challenge => Text(challenge.Params, "EnemyType") is null or "" or "Player", 1);
        else if (JobChallengeTable.TryGet("Grinder_PVPKill", out var grinder))
            JobExperience.Award(connection, (uint)grinder.GrinderXp, grinder.Index, playerName: kill.Victim);

        Advance(connection, "PvPKill", challenge => (!isAssist || Flag(challenge.Params, "AssistsCountAsKills"))
            && (!Flag(challenge.Params, "Falling") || kill.Falling)
            && (!Flag(challenge.Params, "MustBeFirstKill") || kill.IsFirstOfRound)
            && (!Flag(challenge.Params, "MustBeLastEnemyToKillMe") || kill.IsRevenge)
            && (!Flag(challenge.Params, "RequireVictimCarryingFlag") || kill.CarriedFlag)
            && Number(challenge.Params, "MinimumArmourValue") <= 0
            && (!Flag(Property(challenge.Params, "ItemSpecFilter"), "TestForItem")
                || kill.WeaponCrc is { } weapon && ItemMatches(Property(challenge.Params, "ItemSpecFilter"), weapon)), 1);
    }

    public static void FlagCaptured(PlayerConnection connection, bool takenFromBase, bool winsRound)
    {
        Advance(connection, "PVPFlagCaptured", challenge => (!Flag(challenge.Params, "TakenFromEnemyBase") || takenFromBase)
            && (!Flag(challenge.Params, "WinningRoundCapture") || winsRound), 1);

        if (JobChallengeTable.TryGet("Grinder_PVPCaptureFlag", out var grinder))
            JobExperience.Award(connection, (uint)grinder.GrinderXp, grinder.Index);
    }

    public static void LastKill(PlayerConnection connection, string of)
        => Advance(connection, "PVPLastKill", challenge => Text(challenge.Params, "MustBeLastKillOf") == of, 1);

    public static void TeamGameEnded(PlayerConnection connection, string end, string mode, string? wonBy)
    {
        Advance(connection, "PvPMatchOrRoundEnd", challenge => Text(challenge.Params, "EndType") == end && IsGameMode(challenge, mode), 1);

        if (wonBy is null)
            return;

        Advance(connection, "PvPWin", challenge => Text(challenge.Params, "WinType") == end && IsGameMode(challenge, mode)
            && Flag(Property(Property(challenge.Params, "ValidWinMethods"), wonBy), "Value"), 1);

        if (end == "Match" && JobChallengeTable.TryGet("Grinder_PVPWinMatch", out var grinder))
            JobExperience.Award(connection, (uint)grinder.GrinderXp, grinder.Index);
    }

    private static bool IsGameMode(JobChallengeInfo challenge, string mode)
        => Text(challenge.Params, "GameMode") is "None" or null || Text(challenge.Params, "GameMode") == mode;

    public static void Died(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(IsResetByDeath))
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Select(active => IsResetByDeath(active) ? active with { Progress = 0 } : active)];
        connection.SaveState();
    }

    private static bool IsResetByDeath(ActiveJobChallenge active)
        => active.Progress > 0 && JobChallengeTable.TryGet(active.Name, out var challenge) && challenge.ResetOnDeath && active.Progress < challenge.Number;

    public static void Interacted(PlayerConnection connection, string entity)
        => Advance(connection, "InteractWithEntity", challenge => Text(challenge.Params, "Entity") == entity, 1);

    public static void Menu(PlayerConnection connection, string action, string menu)
        => Advance(connection, action, challenge => Text(challenge.Params, "MenuType") == menu, 1);

    public static void VideoWatched(PlayerConnection connection, string video)
        => Advance(connection, "CompleteFullScreenVideo", challenge => Text(challenge.Params, "Video") == video, 1);

    public static void InputState(PlayerConnection connection, string state)
        => Advance(connection, "InputType", challenge => Property(challenge.Params, "InputTypeEntries") is { ValueKind: JsonValueKind.Array } entries
            && entries.EnumerateArray().Any(entry => Text(entry, "InputType") == state), 1);

    public static void Simple(PlayerConnection connection, string action)
        => Advance(connection, action, _ => true, 1);

    public static void Equipped(PlayerConnection connection, uint itemCrc)
        => Advance(connection, Equip, challenge => ItemMatches(Property(challenge.Params, "ItemSpecFilter"), itemCrc), 1);

    public static void Repaired(PlayerConnection connection, uint itemCrc)
        => Advance(connection, "Repair", challenge => ItemMatches(Property(challenge.Params, "ItemSpecFilter"), itemCrc), 1);

    public static void Sold(PlayerConnection connection, uint itemCrc, int count)
        => Advance(connection, "SellItem", challenge => ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc), (uint)Math.Max(count, 0));

    public static void Earned(PlayerConnection connection, string source, string currency, int amount)
        => Advance(connection, "EarnOrSpendCoins", challenge => Text(challenge.Params, "Method") == "Earn"
            && Text(challenge.Params, "CurrencySourceType") == source
            && Text(challenge.Params, "CurrencyType") == currency, (uint)Math.Max(amount, 0));

    public static void Spent(PlayerConnection connection, string sink, string currency, int amount)
        => Advance(connection, "EarnOrSpendCoins", challenge => Text(challenge.Params, "Method") == "Spend"
            && Text(challenge.Params, "CurrencySinkType") == sink
            && Text(challenge.Params, "CurrencyType") == currency
            && Property(challenge.Params, "MoreThan") is var minimum && (minimum.ValueKind != JsonValueKind.Number || amount > minimum.GetDouble()), (uint)Math.Max(amount, 0));

    public static void BlueprintSold(PlayerConnection connection, int count)
        => Advance(connection, "BlueprintSold", _ => true, (uint)Math.Max(count, 0));

    public static void TookFromMail(PlayerConnection connection, RewardMailType? rewardType, uint itemCrc)
        => Advance(connection, "LootStorage", challenge => Text(challenge.Params, "FromMail") == "Yes"
            && (Text(challenge.Params, "FromRewardMailType") is not { Length: > 0 } type || type == rewardType?.ToString())
            && ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc), 1);

    public static void MysteryBoxOpened(PlayerConnection connection, MysteryBoxRarity rarity)
        => Advance(connection, "OpenMysteryBox", challenge => !Enum.TryParse<MysteryBoxRarity>(Text(challenge.Params, "MinimumRarity"), out var minimum)
            || rarity >= minimum, 1);

    public static void ChestFound(PlayerConnection connection, string chest)
        => Advance(connection, FindChest, challenge => LootChests.HasTag(chest, Text(Property(challenge.Params, "ChestCheck"), "ChestTag")), 1);

    public static IReadOnlyList<(uint ItemCrc, int Count)> ItemsInChest(PlayerConnection connection, string chest)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return [];

        List<(uint, int)> items = [];

        foreach (var active in jobRank.ActiveJobChallengeList)
        {
            if (!JobChallengeTable.TryGet(active.Name, out var challenge) || !IsPossess(challenge) || active.Progress >= challenge.Number)
                continue;

            var drop = Property(challenge.Params, "DropInChests");
            var filter = Property(challenge.Params, "ItemSpec");
            var count = (int)Number(drop, "NumberToDrop");

            if (count > 0 && Flag(filter, "SpecificItem") && LootChests.HasTag(chest, Text(Property(drop, "ChestCheck"), "ChestTag"))
                && Text(Property(Property(filter, "ItemSpec"), "ItemSpec"), "Resource") is { Length: > 0 } resource)
                items.Add((Util.ComputeCrc32(resource), count));
        }

        return items;
    }

    public static void RecipeScrollUsed(PlayerConnection connection, string variant, bool alreadyKnown)
        => Advance(connection, "LearnRecipe", challenge => Text(challenge.Params, "LearnMethod") == "Scroll"
            && Flag(challenge.Params, "OnlyIfAlreadyKnown") == alreadyKnown
            && (Text(challenge.Params, "RecipeVariant") is not { Length: > 0 } wanted || wanted == variant), 1);

    public static void Harvested(PlayerConnection connection, uint itemCrc, int count)
        => Advance(connection, Harvest, challenge => ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc), (uint)Math.Max(count, 0));

    public static void RaceCompleted(PlayerConnection connection)
    {
        var isOwnIsland = connection.CharacterId is { } character && connection.WorldManager.Info is { IsIsland: true } info && info.IsOwnedBy(character);

        Advance(connection, "CompleteRace", challenge => isOwnIsland || !challenge.OnlyOnOwnIsland, 1);
    }

    public static void Published(PlayerConnection connection, string activity)
    {
        Simple(connection, "PublishIsland");
        Advance(connection, "ShareIsland", challenge => !Flag(challenge.Params, "RequireActivity") || Text(challenge.Params, "RequiredActivity") == activity, 1);
    }

    public static void LikedIsland(PlayerConnection connection, bool own, bool friend)
        => Advance(connection, "LikeIsland", challenge => (!own || Flag(challenge.Params, "CanBeOwnIsland")) && (!friend || Flag(challenge.Params, "CanBeFriendIsland")), 1);

    public static void EngagedWithIsland(PlayerConnection connection, bool first, bool rewarded)
        => Advance(connection, "EngageWithHomeIsland", challenge => (first || !Flag(challenge.Params, "MustBeDifferentIslands"))
            && (rewarded || !Flag(challenge.Params, "MustHaveEarnedReward")), 1);

    public static void RewardTrackStage(PlayerConnection connection, string track)
        => Advance(connection, "CompleteRewardTrackStage", challenge => Text(challenge.Params, "RewardTrack") == track, 1);

    public static void IslandCount(PlayerConnection connection, string action, int change, int total)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var progress = jobRank.ActiveJobChallengeList.ToDictionary(active => active.Name, active => active.Progress, StringComparer.OrdinalIgnoreCase);

        Update(connection, jobRank, action, challenge =>
        {
            var current = progress[challenge.Name];

            if (Flag(challenge.Params, "CountExisting"))
                return Flag(challenge.Params, "CountNegativeDeltas") ? (uint)Math.Max(total, 0) : Math.Max(current, (uint)Math.Max(total, 0));

            return change >= 0 || Flag(challenge.Params, "CountNegativeDeltas") ? (uint)Math.Max(current + change, 0) : current;
        });
    }

    public static void PhotoTaken(PlayerConnection connection, IReadOnlyList<int> entityIds, Vector3 camera, Vector3 direction)
        => Advance(connection, "TakePhoto", challenge => !Flag(challenge.Params, "MustBeSelfie") && Text(challenge.Params, "MustBePhotoOf") switch
        {
            "Player" when Property(challenge.Params, "PlayerPhotoParams") is var player && !Flag(player, "MustBeFriend") && !Flag(player, "MustBeDifferentPlayers")
                => InPhoto(connection, entityIds, camera, Number(player, "MaxDistance"), entity => entity.TryGetComponent<ClientPlayerAspectsComponent>(out _)),
            "Viewpoint" when Property(challenge.Params, "ViewpointPhotoParams") is var viewpoint
                => ViewpointInPhoto(connection, camera, direction * Number(viewpoint, "MaxDistance"), Number(viewpoint, "MaxRadius")),
            _ => false
        }, 1);

    private static bool ViewpointInPhoto(PlayerConnection connection, Vector3 camera, Vector3 reach, float maxRadius)
        => connection.WorldManager.EntityManager.Entities.Any(entity =>
            entity.Name.Equals(IslandPublishingTable.Data.ViewpointEntity, StringComparison.OrdinalIgnoreCase)
            && CentreOf(entity) is Vector3 centre && DistanceToSegment(centre - camera, reach) < maxRadius);

    private static Vector3? CentreOf(Entity entity)
    {
        if (!entity.TryGetComponent<TransformComponent>(out var transform))
            return null;

        Vector3Int[] cells = entity.TryGetComponent<ClientVoxelLinkComponent>(out var link)
            ? [.. link.GetWorldVoxels(transform.Position, transform.YawDegrees).Select(voxel => voxel.Item1)] : [];

        return cells.Length == 0 ? transform.Position + new Vector3(0, 0.5f, 0)
            : new Vector3((float)cells.Average(cell => cell.X), (float)cells.Average(cell => cell.Y), (float)cells.Average(cell => cell.Z)) + new Vector3(0.5f);
    }

    private static float DistanceToSegment(Vector3 point, Vector3 end)
    {
        var length = end.LengthSquared();

        return length == 0 ? point.Length() : Vector3.Distance(point, end * Math.Clamp(Vector3.Dot(point, end) / length, 0, 1));
    }

    private static bool InPhoto(PlayerConnection connection, IReadOnlyList<int> entityIds, Vector3 camera, float maxDistance, Func<Entity, bool> isSubject)
        => entityIds.Any(id => id != connection.PlayerEntity.Id
                && connection.WorldManager.EntityManager.TryGetEntity(id, out var entity) && isSubject(entity)
                && Combat.PositionOf(entity) is Vector3 subject && Vector3.Distance(camera, subject) <= maxDistance);

    public static void InventoryChanged(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        Update(connection, jobRank, Possess, challenge => (uint)CountPossessed(connection, Property(challenge.Params, "ItemSpec")));
    }

    private static void Advance(PlayerConnection connection, string action, Func<JobChallengeInfo, bool> matches, uint amount)
    {
        if (amount == 0 || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var progress = jobRank.ActiveJobChallengeList.ToDictionary(active => active.Name, active => active.Progress, StringComparer.OrdinalIgnoreCase);
        Update(connection, jobRank, action, challenge => matches(challenge) ? progress[challenge.Name] + amount : progress[challenge.Name]);
    }

    private static void Update(PlayerConnection connection, ClientJobRankComponent jobRank, string action, Func<JobChallengeInfo, uint> next)
    {
        List<ActiveJobChallenge> active = [.. jobRank.ActiveJobChallengeList];
        List<JobChallengeInfo> reached = [];
        var changed = false;

        for (var i = 0; i < active.Count; i++)
        {
            if (!JobChallengeTable.TryGet(active[i].Name, out var challenge)
                || !challenge.Action.Equals(action, StringComparison.OrdinalIgnoreCase)
                || active[i].Progress >= challenge.Number && !IsPossess(challenge))
                continue;

            var progress = Math.Min(next(challenge), (uint)challenge.Number);

            if (progress == active[i].Progress)
                continue;

            var wasReached = active[i].Progress >= challenge.Number;

            active[i] = active[i] with { Progress = progress };
            changed = true;

            Console.WriteLine($"[Challenge] {challenge.Name} {progress}/{challenge.Number}");

            if (progress >= challenge.Number)
                reached.Add(challenge);
            else if (wasReached)
                SetTodoComplete(connection, challenge.Name, false);
        }

        if (!changed)
            return;

        jobRank.ActiveJobChallengeList = active;

        foreach (var challenge in reached)
            Reached(connection, challenge);

        connection.SaveState();
    }

    private static void Reached(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!challenge.CompleteWhenProgressReached)
        {
            SetTodoComplete(connection, challenge.Name, true);
            Console.WriteLine($"[Challenge] {challenge.Name} ready to submit");
            return;
        }

        Finish(connection, challenge);
    }

    public static void Cancel(PlayerConnection connection, byte taskId, byte reason)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList)
            || todoList.TodoTaskList.Find(task => task.Id == taskId) is not { } task)
        {
            Console.WriteLine($"[Challenge] remove todo task {taskId} rejected: no such task");
            return;
        }

        if (JobChallengeTable.TryGet(task.JobChallenge, out var challenge) && !challenge.CanBeCancelled)
        {
            Console.WriteLine($"[Challenge] remove {challenge.Name} rejected: cannot be cancelled");
            return;
        }

        todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(other => other.Id != taskId)];

        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !active.Name.Equals(task.JobChallenge, StringComparison.OrdinalIgnoreCase))];

        connection.SaveState();

        Console.WriteLine($"[Challenge] {task.JobChallenge} cancelled (todo task {taskId}, reason {reason})");
    }

    private static void GiveLoot(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (challenge.LootTable.Length == 0)
            return;

        if (!challenge.PutAwardsInInventory)
        {
            Console.WriteLine($"[Challenge] {challenge.Name} loot {challenge.LootTable} not given: only inventory awards are supported");
            return;
        }

        var drops = LootTable.Roll(challenge.LootTable, "");

        foreach (var drop in drops)
        {
            var name = ItemTable.NameOf(ItemTable.IndexOf(drop.ItemCrc));
            var materials = LootTable.MaterialCrcs(drop.Materials);

            if (!connection.WorldManager.Info.HasTemporaryInventory && InventoryItems.Give(connection, drop.ItemCrc, drop.Count, materials, drop.TeachItem))
                Console.WriteLine($"[Challenge] {challenge.Name} loot {drop.Count} x {name}");
            else
                Console.WriteLine(Mailbox.SendItem(connection, "SHOP_SENTTOMAILPOPUP_TITLE", "SHOP_SENTTOMAILPOPUP_MESSAGE", drop.ItemCrc, drop.Count, materials, drop.TeachItem)
                    ? $"[Challenge] {challenge.Name} loot {drop.Count} x {name} mailed: inventory full"
                    : $"[Challenge] {challenge.Name} loot {drop.Count} x {name} lost");
        }

        if (drops.Count == 0)
            Console.WriteLine($"[Challenge] {challenge.Name} loot {challenge.LootTable} rolled nothing");
    }

    public static void Submit(PlayerConnection connection, uint challengeCrc)
    {
        if (!JobChallengeTable.TryGet(challengeCrc, out var challenge)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine($"[Challenge] submit 0x{challengeCrc:X8} rejected: not active");
            return;
        }

        if (IsPossess(challenge))
            InventoryChanged(connection);

        var progress = jobRank.ActiveJobChallengeList
            .Where(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))
            .Select(active => active.Progress)
            .FirstOrDefault();

        if (progress < challenge.Number)
        {
            Console.WriteLine($"[Challenge] submit {challenge.Name} rejected: {progress}/{challenge.Number}");
            return;
        }

        if (IsPossess(challenge) && RequiresHandIn(challenge))
            TakeItems(connection, Property(challenge.Params, "ItemSpec"), challenge.Number);

        Finish(connection, challenge);
    }

    private static bool IsPossess(JobChallengeInfo challenge) => challenge.Action.Equals(Possess, StringComparison.OrdinalIgnoreCase);

    public static void Finish(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Where(active => !active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))];

        if (!jobRank.CompletedJobChallengeList.Contains(challenge.Name, StringComparer.OrdinalIgnoreCase))
            jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList, challenge.Name];

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !task.JobChallenge.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))];

        Console.WriteLine($"[Challenge] {challenge.Name} complete, {challenge.Xp} XP");

        JobExperience.Award(connection, (uint)Math.Max(challenge.Xp, 0), challenge.Index);
        GiveLoot(connection, challenge);

        if (challenge.LearnRecipeVariant.Length > 0)
            TeacherItems.LearnRecipe(connection, challenge.LearnRecipeVariant);

        if (challenge.MailReward.Length > 0)
            Mailbox.SendReward(connection, challenge.MailReward, challenge.Name, IslandEngagements.IslandOf(connection, challenge.Name));

        if (JobChallenges.IsOldCityEnd(challenge))
            JobChallenges.FinishOldCity(connection);
        else if (challenge.Next.Length > 0 && JobChallengeTable.TryGet(challenge.Next, out var next))
            JobChallenges.Start(connection, next);
        else
            JobChallenges.ChainFinished(connection, challenge);

        JobChallenges.StartUnlockedOldCity(connection, challenge);

        connection.SaveState();
        IslandEngagements.ChallengeFinished(connection, challenge);
    }

    private static bool RequiresHandIn(JobChallengeInfo challenge) => Flag(challenge.Params, "RequiresHandIn");

    private static void SetTodoComplete(PlayerConnection connection, string challengeName, bool complete)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            return;

        todoList.TodoTaskList = [.. todoList.TodoTaskList.Select(task => task.JobChallenge.Equals(challengeName, StringComparison.OrdinalIgnoreCase)
            ? task with { Complete = complete }
            : task)];
    }

    private static void TakeItems(PlayerConnection connection, JsonElement filter, int amount)
    {
        if (connection.WorldManager.Info.HasTemporaryInventory || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        var entityManager = connection.WorldManager.EntityManager;
        List<int> list = [.. inventory.InventoryEntityList];

        for (var slot = 0; slot < list.Count && amount > 0; slot++)
        {
            if (list[slot] == 0
                || !entityManager.TryGetEntity(list[slot], out var item)
                || !item.TryGetComponent<InventoryItemComponent>(out var itemComponent)
                || itemComponent.InventorySlotData.Name is not uint crc
                || !ItemMatches(filter, crc))
                continue;

            var taken = Math.Min(amount, itemComponent.InventorySlotData.Count);
            amount -= taken;

            Console.WriteLine($"[Challenge] handed in {taken} x {ItemTable.NameOf(ItemTable.IndexOf(crc))} from slot {slot}");

            if (itemComponent.InventorySlotData.Count > taken)
            {
                itemComponent.InventorySlotData = itemComponent.InventorySlotData.WithCount(itemComponent.InventorySlotData.Count - taken);
                continue;
            }

            list[slot] = 0;
            entityManager.RemoveEntity(item.Id);
            connection.PlayerConnectionManager.BroadcastRemovedAfterSync(item.Id);
        }

        inventory.InventoryEntityList = list;
    }

    private static bool KillMatches(JsonElement parameters, Entity target, uint? weaponCrc, bool inOneHit)
    {
        var check = Property(parameters, "KillCheckParams");
        var filter = Property(check, "EntityFilter");

        if (Text(filter, "SelectionType") == "SpecificEntity")
            return string.Equals(Text(filter, "SpecificEntity"), target.Name, StringComparison.OrdinalIgnoreCase);

        if (Text(filter, "SelectionType") is { Length: > 0 } selection && selection != "EntityWithTag")
            return false;

        if (Text(filter, "EntityWithTag") is { Length: > 0 } tag
            && !target.TextListParameter("taglist").Contains(tag, StringComparer.OrdinalIgnoreCase))
            return false;

        if (Flag(check, "InOneHit") && !inOneHit)
            return false;

        return ItemMatches(Property(check, "ItemSpecFilter"), weaponCrc);
    }

    private static bool ItemMatches(JsonElement filter, uint? itemCrc)
    {
        if (!Flag(filter, "TestForItem"))
            return true;

        if (itemCrc is not uint crc)
            return false;

        if (Flag(filter, "SpecificItem"))
        {
            var resource = Text(Property(Property(filter, "ItemSpec"), "ItemSpec"), "Resource");
            return !string.IsNullOrEmpty(resource) && Util.ComputeCrc32(resource) == crc;
        }

        var entries = Property(Property(filter, "ResourceTags"), "FilterEntries");

        if (entries.ValueKind != JsonValueKind.Array)
            return true;

        var itemTags = ItemTagTable.TryGet(crc, out var tags) ? tags : [];

        foreach (var entry in entries.EnumerateArray())
        {
            var values = Property(Property(entry, "TagList"), "Values");
            List<uint> wanted = values.ValueKind == JsonValueKind.Array
                ? [.. values.EnumerateArray().Select(value => Util.ComputeCrc32(Text(value, "Value") ?? ""))]
                : [];

            var matches = Text(entry, "Logic") == "Or"
                ? wanted.Any(itemTags.Contains)
                : wanted.All(itemTags.Contains);

            if (matches == Flag(entry, "InverseLogic"))
                return false;
        }

        return true;
    }

    private static int CountPossessed(PlayerConnection connection, JsonElement filter)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return 0;

        var entityManager = connection.WorldManager.EntityManager;
        var count = 0;

        foreach (var entityId in inventory.InventoryEntityList)
        {
            if (entityId != 0
                && entityManager.TryGetEntity(entityId, out var item)
                && item.TryGetComponent<InventoryItemComponent>(out var itemComponent)
                && itemComponent.InventorySlotData.Name is uint crc
                && ItemMatches(filter, crc))
                count += itemComponent.InventorySlotData.Count;
        }

        return count;
    }

    private static JsonElement Property(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string? Text(JsonElement element, string name)
        => Property(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static float Number(JsonElement element, string name)
        => Property(element, name) is { ValueKind: JsonValueKind.Number } value ? value.GetSingle() : 0f;

    private static bool Flag(JsonElement element, string name)
        => Property(element, name).ValueKind == JsonValueKind.True;
}
