using System.Linq;
using System.Text.Json;
using SkySaga.Game.Database;
using SkySaga.Game.Managers.World;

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
    public const string PhotoLikes = "GetPhotoLike";
    public const string FindChest = "FindChest";
    public const string DiscoverLandmark = "DiscoverLandmark";
    private const float LongestStep = 4f;
    private const float DayStart = 0.25f;
    private const float DayEnd = 0.75f;

    private const string Attack = "Attack";
    private const string CompleteAllQuests = "CompleteAllQuests";
    private const string LaunchProjectile = "LaunchProjectile";
    private const string DigVoxel = "DigVoxel";
    private const string ActivateBuildingGrid = "ActivateBuildingGrid";
    private const string EnterMovementState = "EnterMovementState";
    private const string AiCreature = "aicreature";
    private const string RealmMaterial = "Biome";
    private const string AnyColour = "_Basic";
    private const string KnowRecipe = "KnowRecipe";
    public const string MakeAFriend = "MakeAFriend";
    private static readonly TimeSpan FriendsCheckInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PhotoLikesCheckInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan EquipmentCheckInterval = TimeSpan.FromSeconds(2);
    private const string EnterEntityProximityArea = "EnterEntityProximityArea";
    private const string EquipmentDamaged = "EquipmentDamaged";

    private static readonly HashSet<string> SupportedActions = new([Kill, Equip, Harvest, Possess, IslandVisits, IslandLikes, PhotoLikes, FindChest, DiscoverLandmark, KnowRecipe, MakeAFriend, "AcceptFriendRequest",
        "TakePhoto", "EnterBiome", "CompleteAdventure", "CompleteNarrative", "CompleteQuest", "CompleteRace", "PvPKill", "PvPMatchOrRoundEnd", "PvPWin", "KillAssist",
        "PVPFlagCaptured", "PVPLastKill", "BuildOff", "Repair", "SellItem", "BuyItem", "ConsumeItem", "Craft", "Place", "LearnRecipe", "EarnOrSpendCoins",
        "LogicNetworkCreateConnection", "InteractWithEntity", CompleteAllQuests, "Emote", Attack, CompleteDungeon,
        "RaceLeaderboardEntries", "ShareIsland", "EngageWithHomeIsland", "UseVoxelCreationTool", LaunchProjectile, DigVoxel, ActivateBuildingGrid, EnterMovementState, "LikeIsland",
        "LootStorage", "OpenMenu", "CloseMenu", "BlueprintComplete", "OpenMysteryBox", EnterEntityProximityArea, "EarnXP", "CompleteFullScreenVideo", "PublishIsland", EquipmentDamaged, "WatchAnimatedSequence"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> PlaceBoundActions = new([Kill, Harvest, FindChest, DiscoverLandmark, "TakePhoto", "EnterBiome", "CompleteAdventure", CompleteAllQuests, Attack,
        LaunchProjectile, DigVoxel, ActivateBuildingGrid, EnterMovementState, "CompleteRace", "BlueprintComplete", EnterEntityProximityArea], StringComparer.OrdinalIgnoreCase);

    public static bool IsSupported(JobChallengeInfo challenge)
        => SupportedActions.Contains(challenge.Action) && challenge.Action switch
        {
            Kill => !AdventureQuestTable.IsMissingBoss(Text(Property(Property(challenge.Params, "KillCheckParams"), "EntityFilter"), "SpecificEntity") ?? ""),
            "PvPKill" => Number(challenge.Params, "MinimumArmourValue") <= 0,
            "TakePhoto" => !Flag(Property(challenge.Params, "PlayerPhotoParams"), "MustBeFriend")
                && !Flag(Property(challenge.Params, "PlayerPhotoParams"), "MustBeDifferentPlayers"),
            _ => true
        };

    public static bool IsPossibleHere(PlayerConnection connection, JobChallengeInfo challenge, Lazy<QuestSupply> supply)
    {
        var world = connection.WorldManager;
        var parameters = challenge.Params;

        bool HasCreature(JsonElement check)
            => world.EntityManager.Entities.Any(entity => HasTag(entity, AiCreature) && KillMatches(connection, check, entity, null, false));

        switch (challenge.Action)
        {
            case Attack:
                return world.EntityManager.Entities.Any(entity => HasTag(entity, AiCreature) && HasTag(entity, Text(parameters, "EnemyWithTag") ?? ""));
            case Kill:
                return HasCreature(Property(parameters, "KillCheckParams"));
            case "TakePhoto":
                return Text(parameters, "MustBePhotoOf") switch
                {
                    "Creature" => HasCreature(Property(Property(parameters, "CreaturePhotoParams"), "CreatureCheck")),
                    "Landmark" => HasLandmark(connection, Property(Property(parameters, "LandmarkPhotoParams"), "LandmarkCheck")),
                    _ => true
                };
            case "Emote":
                return connection.PlayerEntity.TryGetComponent<ClientEmoteComponent>(out var emotes)
                    && emotes.AvailableEmotes.Any(emote => QuestVendorTable.HasTag(EmoteTable.NameOf(emote), Text(Property(parameters, "Emote"), "EmoteWithTag") ?? ""))
                    && (!Flag(parameters, "NextToEntity") || world.EntityManager.Entities.Any(entity => EntityMatches(Property(Property(parameters, "EntityVacinityParams"), "EntityFilter"), entity)))
                    && (Text(parameters, "WithinLandmark") is not { Length: > 0 } place || world.Landmarks.Find(place) is not null);
            case "Craft":
                return RecipeTable.TryGetByOutput(ItemOf(Property(parameters, "ItemSpecFilter")), out var recipe)
                    && CanColourHere(connection, recipe)
                    && recipe.MaterialInputs.OfType<RecipeInput>().Concat(recipe.ExtraInputs).All(input => input.IsTag
                        || supply.Value.Of(Util.ComputeCrc32(input.Resource), null) >= input.Quantity * MathF.Ceiling(challenge.Number / (float)Math.Max(recipe.OutputQuantity, 1)))
                    && (recipe.Device == RecipeTable.HandCrafting || world.EntityManager.Entities.Any(entity => entity.Name.Equals(recipe.Device, StringComparison.OrdinalIgnoreCase)));
            case Possess when Number(Property(parameters, "DropInChests"), "NumberToDrop") > 0:
                return world.EntityManager.Entities.Any(entity => LootChests.IsLootChest(entity) && ChestMatches(connection, challenge, Property(Property(parameters, "DropInChests"), "ChestCheck"), entity));
            case Possess when Number(Property(parameters, "DropFromKills"), "NumberToDrop") > 0:
                return HasCreature(Property(Property(parameters, "DropFromKills"), "KillCheck"));
            case Possess:
                return supply.Value.Of(ItemOf(Property(parameters, "ItemSpec")), WantedMaterial(connection, Property(parameters, "ItemSpec"), 0)) >= challenge.Number;
            default:
                return true;
        }
    }

    private static bool CanColourHere(PlayerConnection connection, RecipeInfo recipe)
        => connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book)
            && book.RecipeList.Find(known => known.Recipe == recipe.WireIndex) is { } entry
            && entry.Variants.Select(RecipeVariantTable.NameOf).OfType<string>().Any(name => name.EndsWith(AnyColour, StringComparison.Ordinal)
                || MapSettings.PaletteOf(connection.WorldManager.Definition.Spec) is { Length: > 0 } palette && name.EndsWith(palette, StringComparison.Ordinal));

    private static uint ItemOf(JsonElement filter) => Util.ComputeCrc32(Text(Property(Property(filter, "ItemSpec"), "ItemSpec"), "Resource") ?? "");

    private static bool HasLandmark(PlayerConnection connection, JsonElement check)
        => connection.WorldManager.Landmarks.All.Any(landmark => LandmarkMatches(connection, check, landmark.Name));

    private static bool IsForThisWorld(PlayerConnection connection, JobChallengeInfo challenge)
    {
        var world = connection.WorldManager;
        var spec = world.Definition.Spec;

        if (challenge.OnlyOnOwnIsland && !IsOnOwnIsland(connection) || PlaceOf(connection) is { } place && !challenge.Places.Contains(place))
            return false;

        return (challenge.Adventure.Length == 0 || challenge.Adventure == MapSettings.AdventureOf(spec))
            && (challenge.Biome.Length == 0 || challenge.Biome == MapSettings.BiomeOf(spec))
            && (challenge.ValidDifficulties.Count == 0 || MapSettings.AdventureOf(spec) is not null && challenge.ValidDifficulties.Contains(MapSettings.DifficultyOf(spec)))
            && challenge.AdventureType switch
            {
                "HomeIsland" => world.Info.IsIsland,
                "Social" => world.Info.Kind == Data.Entities.WorldKind.Hub,
                _ => true
            };
    }

    private static string? PlaceOf(PlayerConnection connection) => connection.WorldManager.Info switch
    {
        { Kind: Data.Entities.WorldKind.Hub } => "Hub",
        { IsIsland: true } => IsOnOwnIsland(connection) ? "OwnIsland" : "Island",
        { Kind: Data.Entities.WorldKind.BuildOff or Data.Entities.WorldKind.TeamDeathmatch or Data.Entities.WorldKind.CaptureTheFlag } => "Match",
        _ => null
    };

    private static bool IsOnOwnIsland(PlayerConnection connection)
        => connection.CharacterId is { } character && connection.WorldManager.Info is { IsIsland: true } info && info.IsOwnedBy(character);

    private static string IslandKey(PlayerConnection connection) => (connection.WorldManager.Info.PublishedOf ?? connection.WorldManager.Info.Id).ToString();

    private static bool HasFriendsNearby(PlayerConnection connection, int required)
        => required <= 0 || connection.CharacterId is { } character
            && connection.PlayerConnectionManager.GetAllConnections()
                .Count(other => other != connection && other.CharacterId is { } id && PublishStore.AreFriends(character, id)) >= required;

    private static bool IsRightTime(PlayerConnection connection, JobChallengeInfo challenge)
    {
        if (!challenge.OnlyAtDay && !challenge.OnlyAtNight)
            return true;

        var clock = connection.WorldManager.EntityManager.Entities
            .Select(entity => entity.TryGetComponent<ClientTimeOfDayComponent>(out var component) ? component : null)
            .FirstOrDefault(component => component is not null);

        if (clock is null)
            return false;

        var isDay = clock.CurrentTime(RakNet.RakNet.GetTime()) / (float)TimeOfDayComponent.DayLength is >= DayStart and < DayEnd;

        return isDay ? !challenge.OnlyAtNight : !challenge.OnlyAtDay;
    }

    public static void EnteredWorld(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        foreach (var active in jobRank.ActiveJobChallengeList.ToList())
        {
            if (!JobChallengeTable.TryGet(active.Name, out var challenge)
                || !(challenge.ResetOnLeave || challenge.ResetOnReturnHome && IsOnOwnIsland(connection))
                || AdventureQuestTable.IsAdventureQuest(challenge.Name) || IsForThisWorld(connection, challenge))
                continue;

            if (challenge.ResetTo.Length > 0)
                JobChallenges.Restart(connection, challenge);
            else if (active.Progress > 0 && active.Progress < challenge.Number)
                jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Select(entry => entry.Name == active.Name ? Emptied(entry) : entry)];
        }

        if (connection.WorldManager.Info.Kind == Data.Entities.WorldKind.Hub)
            JobChallenges.StartForestMastery(connection);

        JobChallenges.StartAutomatic(connection);

        Advance(connection, "EnterBiome", challenge => IsNewSubject(connection, challenge, IslandKey(connection), Flag(challenge.Params, "MustAllBeDifferent")), 1);
    }

    public static void AdventureCompleted(PlayerConnection connection) => Advance(connection, "CompleteAdventure", _ => true, 1);

    private static void QuestCompleted(PlayerConnection connection, JobChallengeInfo finished)
        => Advance(connection, "CompleteQuest", challenge => !Flag(challenge.Params, "UseSpecificQuests")
            && Property(challenge.Params, "NonSpecificQuestSettings") is { ValueKind: JsonValueKind.Object } settings
            && (Text(settings, "Faction") is not { Length: > 0 } faction || faction == finished.Job)
            && Agrees(settings, "IsDaily", finished.Dailies)
            && Agrees(settings, "IsCQ", finished.IsCommunityQuest)
            && Agrees(settings, "IsMasterQuest", finished.Master)
            && Agrees(settings, "IsHomeIslandQuest", finished.IsHomeIslandQuest)
            && Agrees(settings, "IsEndOfChain", finished.Next.Length == 0)
            && Property(settings, "AdventureQuestTypesAllowed") is { ValueKind: JsonValueKind.Array } types
            && types.EnumerateArray().Any(type => type.GetString() == finished.AdventureQuestType), 1);

    private static bool Agrees(JsonElement settings, string name, bool value)
        => Text(settings, name) switch { "Yes" => value, "No" => !value, _ => true };

    public static void Swung(PlayerConnection connection)
        => Advance(connection, Attack, challenge => Text(challenge.Params, "EnemyWithTag") is null or "", 1);

    public static void Attacked(PlayerConnection connection, Entity target, string action, bool attackerInAir, bool victimInAir)
        => Advance(connection, Attack, challenge => Text(challenge.Params, "EnemyWithTag") is { Length: > 0 } tag && HasTag(target, tag)
            && !Flag(challenge.Params, "PVPOnly")
            && Agrees(challenge.Params, "AttackerInAir", attackerInAir)
            && Agrees(challenge.Params, "VictimInAir", victimInAir)
            && (Text(challenge.Params, "WithSpecificAttack") is not { Length: > 0 } specific || specific == action)
            && (Text(challenge.Params, "AttackType") is not { Length: > 0 } type || Text(challenge.Params, "WithSpecificAttackType") != "Yes"
                || (ActionStatTable.Get(action).Tags ?? []).Contains("Attack_" + type))
            && IsNewSubject(connection, challenge, Flag(challenge.Params, "AllowSameTypeButDifferentInstance") ? $"{connection.WorldManager.Info.Id}/{target.Id}" : target.Name,
                Flag(challenge.Params, "MustAllBeDifferent")), 1);

    public static void Assisted(PlayerConnection connection, Entity target, uint? weaponCrc)
    {
        Advance(connection, Kill, challenge => Property(challenge.Params, "KillCheckParams") is var check && Flag(check, "AssistsCountAsKills")
            && !Flag(check, "InOneHit") && KillMatches(connection, check, target, weaponCrc, false)
            && IsNewSubject(connection, challenge, target.Name, Flag(challenge.Params, "MustAllBeDifferent")), 1);

        if (HasTag(target, AiCreature))
            Advance(connection, "KillAssist", challenge => Text(challenge.Params, "EnemyType") is null or "", 1);
    }

    public static void Killed(PlayerConnection connection, Entity target, uint? weaponCrc, bool inOneHit)
    {
        Reset(connection, challenge => challenge.ResetOnKill);
        Advance(connection, Kill, challenge => KillMatches(connection, Property(challenge.Params, "KillCheckParams"), target, weaponCrc, inOneHit)
            && IsNewSubject(connection, challenge, target.Name, Flag(challenge.Params, "MustAllBeDifferent")), 1);

        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) || Combat.PositionOf(target) is not Vector3 position)
            return;

        foreach (var active in jobRank.ActiveJobChallengeList)
        {
            if (!JobChallengeTable.TryGet(active.Name, out var challenge) || !IsPossess(challenge) || active.Progress >= challenge.Number)
                continue;

            var drop = Property(challenge.Params, "DropFromKills");
            var count = (int)Number(drop, "NumberToDrop");

            if (count > 0 && KillMatches(connection, Property(drop, "KillCheck"), target, weaponCrc, inOneHit)
                && Random.Shared.NextSingle() * 100f < Number(drop, "PercentChanceToDrop")
                && QuestItemOf(challenge) is var (itemCrc, materials))
                ResourcePickups.SpawnAt(connection, itemCrc, count, position, materials.Length > 0 ? materials : null);
        }
    }

    private static (uint ItemCrc, uint?[] Materials)? QuestItemOf(JobChallengeInfo challenge)
    {
        var filter = Property(challenge.Params, "ItemSpec");
        var spec = Property(Property(filter, "ItemSpec"), "ItemSpec");

        if (!Flag(filter, "SpecificItem") || Text(spec, "Resource") is not { Length: > 0 } resource)
            return null;

        uint?[] materials = [.. MaterialSlots.Select(slot => Text(Property(Property(Property(spec, "Materials"), slot), "MaterialOrDefault"), "Material"))
            .Select(material => material is { Length: > 0 } ? (uint?)Util.ComputeCrc32(material) : null)];

        return (Util.ComputeCrc32(resource), materials.Any(material => material is not null) ? materials : []);
    }

    private static readonly string[] MaterialSlots = ["Primary", "Secondary", "Tertiary", "Quaternary"];

    public static void LandmarkEntered(PlayerConnection connection, Landmark landmark, bool first)
        => Advance(connection, DiscoverLandmark, challenge => (first || Flag(challenge.Params, "TriggerEveryTime"))
            && LandmarkMatches(connection, Property(challenge.Params, "LandmarkCheck"), landmark.Name)
            && IsNewSubject(connection, challenge, landmark.Name, Flag(challenge.Params, "MustAllBeDifferent")), 1);

    private static bool LandmarkMatches(PlayerConnection connection, JsonElement check, string? landmark)
        => Text(check, "BelongsToLandmark") is not { Length: > 0 } wanted
            || connection.WorldManager.Landmarks.Belongs(landmark, wanted, Flag(check, "IncludeSubLandmarks"));

    public static void Travelled(PlayerConnection connection, float distance)
    {
        if (distance > LongestStep)
            return;

        connection.MetresTravelled += distance;

        if (connection.MetresTravelled < 1f)
            return;

        var metres = MathF.Floor(connection.MetresTravelled);
        connection.MetresTravelled -= metres;
        Advance(connection, "TravelAMetre", _ => true, (uint)metres);
    }

    public static void NarrativeCompleted(PlayerConnection connection, string narrative)
        => Advance(connection, "CompleteNarrative", challenge => !Flag(challenge.Params, "SpecifyEntityNarrativeList") && Text(challenge.Params, "Narrative") == narrative, 1);

    public static IReadOnlyList<string> NarrativesOf(JobChallengeInfo challenge)
    {
        if (challenge.Action != "CompleteNarrative")
            return [];

        if (!Flag(challenge.Params, "SpecifyEntityNarrativeList"))
            return Text(challenge.Params, "Narrative") is { Length: > 0 } narrative ? [narrative] : [];

        return FtueScript.List(Text(Property(Property(challenge.Params, "EntityNarrativeListData"), "NarrativeListParams"), "NarrativeList") ?? "")?.Narratives ?? [];
    }

    private static JsonElement LockOf(JobChallengeInfo challenge) => Property(Property(challenge.Params, "DropInChests"), "LockChestWithKeyItem");

    public static (InventoryItemRef Item, bool IsConsumed)? KeyOf(JobChallengeInfo challenge)
        => Flag(LockOf(challenge), "TestForItem") && Text(Property(Property(LockOf(challenge), "ItemSpec"), "ItemSpec"), "Resource") is { Length: > 0 } key
            ? (new InventoryItemRef { Kind = ItemTable.IndexOf(Util.ComputeCrc32(key)) }, Flag(Property(challenge.Params, "DropInChests"), "KeyItemIsConsumed"))
            : null;

    public static bool UnlockChest(PlayerConnection connection, Entity chest)
    {
        if (connection.WorldManager.Landmarks.QuestOf(chest.Id) is not { } quest
            || !JobChallengeTable.TryGet(quest, out var challenge)
            || KeyOf(challenge) is not var (_, isConsumed)
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(active => active.Name.Equals(quest, StringComparison.OrdinalIgnoreCase) && active.Progress < challenge.Number))
            return true;

        if (CountPossessed(connection, LockOf(challenge)) == 0)
            return false;

        if (isConsumed)
            TakeItems(connection, LockOf(challenge), 1);

        return true;
    }

    public static void Watched(PlayerConnection connection, string sequence)
        => Advance(connection, "WatchAnimatedSequence", challenge => Text(challenge.Params, "AnimatedSequence") == sequence, 1);

    public static void NarrativeListCompleted(PlayerConnection connection, string list)
        => Advance(connection, "CompleteNarrative", challenge => Text(Property(Property(challenge.Params, "EntityNarrativeListData"), "NarrativeListParams"), "NarrativeList") == list, 1);

    public static void EnteredArea(PlayerConnection connection, string area)
        => Advance(connection, EnterEntityProximityArea, challenge => Text(challenge.Params, "ProximityComponentData") == area, 1);

    public static void CameNear(PlayerConnection connection, Vector3 position)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(active => JobChallengeTable.TryGet(active.Name, out var challenge) && challenge.Action == EnterEntityProximityArea
                && Text(challenge.Params, "EntityName") is { Length: > 0 }))
            return;

        Advance(connection, EnterEntityProximityArea, challenge => Text(challenge.Params, "EntityName") is { Length: > 0 } name
            && FtueScript.RangeOf(name) is > 0 and var range
            && connection.WorldManager.EntityManager.Entities.Any(entity => entity.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && Combat.PositionOf(entity) is Vector3 other && Vector3.Distance(other, position) <= range), 1);
    }

    public static void EarnedExperience(PlayerConnection connection, uint amount) => Advance(connection, "EarnXP", _ => true, amount);

    public static void CheckEquipment(PlayerConnection connection)
    {
        if (DateTime.UtcNow < connection.EquipmentCheckDueUtc)
            return;

        connection.EquipmentCheckDueUtc = DateTime.UtcNow + EquipmentCheckInterval;

        if (!connection.IsPlayerInitialized || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        float DamageAt(string? location)
            => Enum.TryParse<ClientEquippedItemComponent.Slot>(location, out var slot) && (int)slot < inventory.InventoryEntityList.Count
                && connection.WorldManager.EntityManager.TryGetEntity(inventory.InventoryEntityList[(int)slot], out var item)
                && item.TryGetComponent<ClientDurabilityComponent>(out var durability) && durability is { Indestructible: false, DurabilityMax: > 0 }
                    ? 1f - durability.Durability / (float)durability.DurabilityMax : 0f;

        Advance(connection, EquipmentDamaged, challenge => Property(challenge.Params, "Locations") is { ValueKind: JsonValueKind.Array } locations
            && locations.EnumerateArray().Any(location => DamageAt(location.GetString()) >= Number(challenge.Params, "DamageFactor")), 1);
    }

    public static void Placed(PlayerConnection connection, string entity)
        => Advance(connection, "Place", challenge => Text(challenge.Params, "PlaceInEntity") == entity, 1);

    public static void UsedGauntlet(PlayerConnection connection, string mode, int size)
        => Advance(connection, "UseVoxelCreationTool", challenge => Text(challenge.Params, "Mode") == mode && size >= Number(challenge.Params, "Size"), 1);

    public static void PlacedItem(PlayerConnection connection, uint itemCrc, IReadOnlyList<uint?>? materials = null)
        => Advance(connection, "Place", challenge => (connection.WorldManager.Match is BuildOffMatch
                ? challenge.Adventure == BuildOffArena
                : challenge.Adventure != BuildOffArena && IsForThisWorld(connection, challenge))
            && Text(challenge.Params, "PlaceInEntity") is null or ""
            && ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc)
            && MaterialsMatch(connection, Property(challenge.Params, "ItemSpec"), materials), 1);

    private static uint? WantedMaterial(PlayerConnection? connection, JsonElement filter, int slot)
    {
        var spec = Property(Property(filter, "ItemSpec"), "ItemSpec");
        var material = Property(Property(Property(spec, "Materials"), MaterialSlots[slot]), "MaterialOrDefault");

        if (Text(material, "Material") is { Length: > 0 } named)
            return Util.ComputeCrc32(named);

        return connection is not null && Text(material, "Type") is { } type && type.StartsWith(RealmMaterial, StringComparison.Ordinal) && int.TryParse(type[RealmMaterial.Length..], out var tier)
            && QuestVendorTable.RealmMaterial(MapSettings.PaletteOf(connection.WorldManager.Definition.Spec), Text(spec, "Resource") ?? "", slot, tier) is { } local
                ? Util.ComputeCrc32(local) : null;
    }

    private static bool MaterialsMatch(PlayerConnection? connection, JsonElement filter, IReadOnlyList<uint?>? materials)
        => !Flag(filter, "SpecificItem") || Enumerable.Range(0, MaterialSlots.Length).All(slot => WantedMaterial(connection, filter, slot) is not { } material
            || materials is not null && slot < materials.Count && materials[slot] == material);

    public static void Crafted(PlayerConnection connection, uint itemCrc, IReadOnlyList<uint?>? materials, uint count)
        => Advance(connection, "Craft", challenge => ItemMatches(Property(challenge.Params, "ItemSpecFilter"), itemCrc)
            && MaterialsMatch(null, Property(challenge.Params, "ItemSpecFilter"), materials), count);

    public static void VendorHelped(PlayerConnection connection, string vendor)
        => Advance(connection, CompleteAllQuests, challenge => Flag(challenge.Params, "AllAdventureNPCs")
            ? !NpcsIn(challenge.Params, "IgnoreNPCs").Contains(vendor)
            : NpcsIn(challenge.Params, "NPCs").Contains(vendor), 1);

    private static List<string?> NpcsIn(JsonElement parameters, string list)
        => Property(parameters, list) is { ValueKind: JsonValueKind.Array } npcs ? [.. npcs.EnumerateArray().Select(entry => Text(entry, "NPC"))] : [];

    public static void Emoted(PlayerConnection connection, string emote)
    {
        if (Combat.PositionOf(connection.PlayerEntity) is not Vector3 position)
            return;

        var world = connection.WorldManager;

        Advance(connection, "Emote", challenge => QuestVendorTable.HasTag(emote, Text(Property(challenge.Params, "Emote"), "EmoteWithTag") ?? "")
            && (Text(challenge.Params, "WithinLandmark") is not { Length: > 0 } place || world.Landmarks.All.Any(landmark => landmark.Contains(position) && world.Landmarks.Belongs(landmark.Name, place, true)))
            && (!Flag(challenge.Params, "NextToEntity") || Property(challenge.Params, "EntityVacinityParams") is var near && world.EntityManager.Entities.Any(entity =>
                entity != connection.PlayerEntity && EntityMatches(Property(near, "EntityFilter"), entity)
                && Combat.PositionOf(entity) is Vector3 other && Vector3.Distance(position, other) <= Number(near, "Distance"))), 1);
    }

    public static void Bought(PlayerConnection connection, uint itemCrc, int count)
        => Advance(connection, "BuyItem", challenge => ItemMatches(Property(challenge.Params, "ItemSpec"), itemCrc), (uint)Math.Max(count, 0));

    public static void Consumed(PlayerConnection connection, uint itemCrc)
        => Advance(connection, "ConsumeItem", challenge => ItemMatches(Property(challenge.Params, "ItemFilter"), itemCrc), 1);

    public static void Wired(PlayerConnection connection, string source, string target)
        => Advance(connection, "LogicNetworkCreateConnection", challenge => IsDevice(Property(challenge.Params, "FromObject"), source)
            && IsDevice(Property(challenge.Params, "ToObject"), target), 1);

    private static bool IsDevice(JsonElement filter, string entity)
        => !Flag(filter, "TestForItem") || Text(Property(Property(filter, "ItemSpec"), "ItemSpec"), "Resource") is { Length: > 0 } item
            && DeviceTable.TryGet(Util.ComputeCrc32(item), out var device) && device.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase);

    public static void RecipesChanged(PlayerConnection connection)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank) && connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book))
            Update(connection, jobRank, KnowRecipe, _ => (uint)book.RecipeList.Count);
    }

    public static void CheckFriends(PlayerConnection connection)
    {
        if (DateTime.UtcNow < connection.FriendsCheckDueUtc || connection.CharacterId is not { } character
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(active => JobChallengeTable.TryGet(active.Name, out var challenge) && challenge.Action == MakeAFriend && active.Progress < challenge.Number))
            return;

        connection.FriendsCheckDueUtc = DateTime.UtcNow + FriendsCheckInterval;
        var friends = PublishStore.FriendsOf(character).Select(friend => friend.ToString()).ToList();

        Update(connection, jobRank, MakeAFriend, challenge =>
        {
            var known = jobRank.ActiveJobChallengeList.Find(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))!;
            return (uint)friends.Count(friend => !known.Subjects.Contains(friend));
        });
    }

    public static void FriendRequestAccepted(PlayerConnection connection, string systemCharacter)
        => Advance(connection, "AcceptFriendRequest", challenge => systemCharacter.Equals(SystemFriends.CharacterOf(challenge), StringComparison.OrdinalIgnoreCase), 1);

    public static void CheckPhotoLikes(PlayerConnection connection)
    {
        if (DateTime.UtcNow < connection.PhotoLikesCheckDueUtc || connection.CharacterId is not { } character
            || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || !jobRank.ActiveJobChallengeList.Any(active => JobChallengeTable.TryGet(active.Name, out var challenge) && challenge.Action == PhotoLikes && active.Progress < challenge.Number))
            return;

        connection.PhotoLikesCheckDueUtc = DateTime.UtcNow + PhotoLikesCheckInterval;

        if (PhotoStore.TakeUnseenLikes(character) is var change and not 0)
            CountTotals(connection, PhotoLikes, change, PhotoStore.TotalLikes(character));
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

        AwardGrinder(connection, "Grinder_PVPCaptureFlag");
    }

    private const string CompleteDungeon = "CompleteEndGameAdventure";

    public static void DungeonCompleted(PlayerConnection connection)
        => Advance(connection, CompleteDungeon, challenge => IsForThisWorld(connection, challenge), 1);

    public static void LastKill(PlayerConnection connection, string of)
        => Advance(connection, "PVPLastKill", challenge => Text(challenge.Params, "MustBeLastKillOf") == of, 1);

    public static void TeamGameEnded(PlayerConnection connection, string end, string mode, string? wonBy)
    {
        Advance(connection, "PvPMatchOrRoundEnd", challenge => Text(challenge.Params, "EndType") == end && IsGameMode(challenge, mode), 1);

        if (wonBy is null)
            return;

        Advance(connection, "PvPWin", challenge => Text(challenge.Params, "WinType") == end && IsGameMode(challenge, mode)
            && Flag(Property(Property(challenge.Params, "ValidWinMethods"), wonBy), "Value"), 1);

        if (end == "Match")
            AwardGrinder(connection, "Grinder_PVPWinMatch");
    }

    public static void RoundLost(PlayerConnection connection) => AwardGrinder(connection, "Grinder_PVPLoseMatch");

    public static void BestPlayer(PlayerConnection connection) => AwardGrinder(connection, "Grinder_PVPManOfTheMatch");

    private static void AwardGrinder(PlayerConnection connection, string name)
    {
        if (JobChallengeTable.TryGet(name, out var grinder))
            JobExperience.Award(connection, (uint)grinder.GrinderXp, grinder.Index);
    }

    private static bool IsGameMode(JobChallengeInfo challenge, string mode)
        => Text(challenge.Params, "GameMode") is "None" or null || Text(challenge.Params, "GameMode") == mode;

    public static void Died(PlayerConnection connection)
    {
        Reset(connection, challenge => challenge.ResetOnDeath);
    }

    public static void Damaged(PlayerConnection connection) => Reset(connection, challenge => challenge.ResetOnDamage);

    public static void Healed(PlayerConnection connection) => Reset(connection, challenge => challenge.ResetOnHeal);

    public static ActiveJobChallenge Restore(ActiveJobChallenge active)
        => JobChallengeTable.TryGet(active.Name, out var challenge) && challenge.ResetAfterSeconds > 0
            && active.Progress > 0 && active.Progress < challenge.Number && active.ResetDeadline <= RakNet.RakNet.GetTime() ? Emptied(active) : active;

    public static void CheckDeadlines(PlayerConnection connection)
    {
        if (connection.PlayerEntity is null || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        var now = RakNet.RakNet.GetTime();

        if (jobRank.ActiveJobChallengeList.Any(active => active.ResetDeadline > 0 && active.ResetDeadline <= now))
            Reset(connection, _ => true, active => active.ResetDeadline > 0 && active.ResetDeadline <= now);
    }

    private static ActiveJobChallenge Emptied(ActiveJobChallenge active) => active with { Progress = 0, Subjects = [], ResetDeadline = 0 };

    private static void Reset(PlayerConnection connection, Func<JobChallengeInfo, bool> applies, Func<ActiveJobChallenge, bool>? only = null)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return;

        bool IsReset(ActiveJobChallenge active) => active.Progress > 0 && only?.Invoke(active) != false
            && JobChallengeTable.TryGet(active.Name, out var challenge) && active.Progress < challenge.Number && applies(challenge);

        var lost = jobRank.ActiveJobChallengeList.Where(IsReset).Select(active => active.Name).ToList();

        if (lost.Count == 0)
            return;

        jobRank.ActiveJobChallengeList = [.. jobRank.ActiveJobChallengeList.Select(active => lost.Contains(active.Name) ? Emptied(active) : active)];
        connection.SaveState();
        Console.WriteLine($"[Challenge] {string.Join(", ", lost)} starts over");
    }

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

    public static void PowerBarConsumed(PlayerConnection connection, bool wasFull)
        => Advance(connection, "PowerBarConsumed", challenge => wasFull || !Flag(challenge.Params, "WasFull"), 1);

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

    public static void ChestFound(PlayerConnection connection, Entity chest)
        => Advance(connection, FindChest, challenge => ChestMatches(connection, challenge, Property(challenge.Params, "ChestCheck"), chest), 1);

    private static bool ChestMatches(PlayerConnection connection, JobChallengeInfo challenge, JsonElement check, Entity chest)
    {
        var landmarks = connection.WorldManager.Landmarks;

        if (AdventureQuestTable.IsMainQuest(challenge.Name) && landmarks.QuestOf(chest.Id) is { } quest)
            return challenge.Name.Equals(quest, StringComparison.OrdinalIgnoreCase);

        return LootChests.HasTag(chest.Name, Text(check, "ChestTag")) && LandmarkMatches(connection, Property(check, "ChestInLandmark"), landmarks.OwnerOf(chest.Id));
    }

    public static IReadOnlyList<(uint ItemCrc, int Count, uint?[] Materials)> ItemsInChest(PlayerConnection connection, Entity chest)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank))
            return [];

        List<(uint, int, uint?[])> items = [];

        foreach (var active in jobRank.ActiveJobChallengeList)
        {
            if (!JobChallengeTable.TryGet(active.Name, out var challenge) || !IsPossess(challenge) || active.Progress >= challenge.Number)
                continue;

            var drop = Property(challenge.Params, "DropInChests");
            var count = (int)Number(drop, "NumberToDrop");

            if (count > 0 && ChestMatches(connection, challenge, Property(drop, "ChestCheck"), chest) && QuestItemOf(challenge) is var (itemCrc, materials))
                items.Add((itemCrc, count, materials));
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
        => Advance(connection, "CompleteRace", challenge => IsOnOwnIsland(connection) || !challenge.OnlyOnOwnIsland, 1);

    public static void Published(PlayerConnection connection, string activity)
    {
        Simple(connection, "PublishIsland");
        Advance(connection, "ShareIsland", challenge => !Flag(challenge.Params, "RequireActivity") || Text(challenge.Params, "RequiredActivity") == activity, 1);
    }

    public static void LikedIsland(PlayerConnection connection, bool own, bool friend)
        => Advance(connection, "LikeIsland", challenge => (!own || Flag(challenge.Params, "CanBeOwnIsland")) && (!friend || Flag(challenge.Params, "CanBeFriendIsland")), 1);

    public static void EngagedWithIsland(PlayerConnection connection, bool rewarded)
        => Advance(connection, "EngageWithHomeIsland", challenge => (rewarded || !Flag(challenge.Params, "MustHaveEarnedReward"))
            && IsNewSubject(connection, challenge, IslandKey(connection), Flag(challenge.Params, "MustBeDifferentIslands")), 1);

    public static void Launched(PlayerConnection connection, uint itemCrc)
        => Advance(connection, LaunchProjectile, challenge => ItemMatches(Property(challenge.Params, "ItemFilter"), itemCrc), 1);

    public static void Dug(PlayerConnection connection, uint? toolCrc)
        => Advance(connection, DigVoxel, challenge => ItemMatches(Property(challenge.Params, "UsingToolFilter"), toolCrc), 1);

    public static void GridActivated(PlayerConnection connection) => Advance(connection, ActivateBuildingGrid, _ => true, 1);

    public static void Moved(PlayerConnection connection, string state)
        => Advance(connection, EnterMovementState, challenge => Text(challenge.Params, "MovementState") == state, 1);

    public static bool KnowsRecipeOf(PlayerConnection connection, JobChallengeInfo challenge)
        => challenge.Action != "Craft" || RecipeTable.TryGetByOutput(ItemOf(Property(challenge.Params, "ItemSpecFilter")), out var recipe)
            && connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book) && book.RecipeList.Any(known => known.Recipe == recipe.WireIndex);

    public static void RecipeLearned(PlayerConnection connection, string variant)
        => Advance(connection, "LearnRecipe", challenge => Text(challenge.Params, "LearnMethod") == "Any"
            && (Text(challenge.Params, "RecipeVariant") is not { Length: > 0 } wanted || wanted == variant), 1);

    private static bool WearsRequired(PlayerConnection connection, JobChallengeInfo challenge)
        => challenge.Equipment.Count == 0 || connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped)
            && challenge.Equipment.All(required => Enum.TryParse<ClientEquippedItemComponent.Slot>(required.Location, out var slot)
                && equipped.EquippedItems[(int)slot] == ItemTable.IndexOf(Util.ComputeCrc32(required.Item)));

    public static void RewardTrackStage(PlayerConnection connection, string track)
        => Advance(connection, "CompleteRewardTrackStage", challenge => Text(challenge.Params, "RewardTrack") == track, 1);

    public static void CountTotals(PlayerConnection connection, string action, int change, int total)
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

    public static void PhotoTaken(PlayerConnection connection, IReadOnlyList<int> entityIds, Vector3 camera, Vector3 direction, Vector3 facing)
        => Advance(connection, "TakePhoto", challenge => (!Flag(challenge.Params, "MustBeSelfie") || Vector3.Dot(direction, facing) < 0) && Text(challenge.Params, "MustBePhotoOf") switch
        {
            "Player" when Property(challenge.Params, "PlayerPhotoParams") is var player && !Flag(player, "MustBeFriend") && !Flag(player, "MustBeDifferentPlayers")
                => InPhoto(connection, entityIds, camera, Number(player, "MaxDistance"), entity => entity.TryGetComponent<ClientPlayerAspectsComponent>(out _)),
            "Viewpoint" when Property(challenge.Params, "ViewpointPhotoParams") is var viewpoint
                => ViewpointInPhoto(connection, camera, direction * Number(viewpoint, "MaxDistance"), Number(viewpoint, "MaxRadius")),
            "None" or null => IsNewSubject(connection, challenge, IslandKey(connection), Flag(challenge.Params, "MustBeDifferentIslands")),
            "Creature" => CreatureInPhoto(connection, challenge, Property(challenge.Params, "CreaturePhotoParams"), entityIds, camera),
            "Landmark" => LandmarkInPhoto(connection, challenge, Property(challenge.Params, "LandmarkPhotoParams"), camera, direction),
            "NPC" when Property(challenge.Params, "NPCPhotoParams") is var npc
                => InPhoto(connection, entityIds, camera, Number(npc, "MaxDistance"), entity => entity.Name.Equals(Text(npc, "EntityName"), StringComparison.OrdinalIgnoreCase)),
            _ => false
        }, 1);

    private static bool CreatureInPhoto(PlayerConnection connection, JobChallengeInfo challenge, JsonElement parameters, IReadOnlyList<int> entityIds, Vector3 camera)
        => entityIds.Any(id => connection.WorldManager.EntityManager.TryGetEntity(id, out var entity)
            && Combat.PositionOf(entity) is Vector3 position && Vector3.Distance(camera, position) <= Number(parameters, "MaxDistance")
            && KillMatches(connection, Property(parameters, "CreatureCheck"), entity, null, false)
            && IsNewSubject(connection, challenge, entity.Name, Flag(parameters, "MustBeDifferentCreatures")));

    private static bool LandmarkInPhoto(PlayerConnection connection, JobChallengeInfo challenge, JsonElement parameters, Vector3 camera, Vector3 direction)
        => connection.WorldManager.Landmarks.All.Any(landmark => landmark.IsHitBy(camera, direction * Number(parameters, "MaxDistance"))
            && LandmarkMatches(connection, Property(parameters, "LandmarkCheck"), landmark.Name)
            && IsNewSubject(connection, challenge, landmark.Name, Flag(parameters, "MustBeDifferentLandmarks")));

    private static bool IsNewSubject(PlayerConnection connection, JobChallengeInfo challenge, string subject, bool mustDiffer)
        => !mustDiffer || !connection.PlayerEntity.TryGetComponent<ClientJobRankComponent>(out var jobRank)
            || jobRank.ActiveJobChallengeList.Find(active => active.Name.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase)) is { } active
                && active.Subjects.Add(subject);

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
                || active[i].Progress >= challenge.Number && !IsPossess(challenge)
                || !IsRightTime(connection, challenge)
                || !HasFriendsNearby(connection, challenge.FriendsRequired)
                || !WearsRequired(connection, challenge)
                || PlaceBoundActions.Contains(action) && !AdventureQuestTable.IsAdventureQuest(challenge.Name) && !IsForThisWorld(connection, challenge))
                continue;

            var progress = Math.Min(next(challenge), (uint)challenge.Number);

            if (progress == active[i].Progress)
                continue;

            var wasReached = active[i].Progress >= challenge.Number;

            active[i] = active[i] with
            {
                Progress = progress,
                ResetDeadline = challenge.ResetAfterSeconds <= 0 || progress >= challenge.Number ? 0
                    : active[i].Progress == 0 ? RakNet.RakNet.GetTime() + (ulong)(challenge.ResetAfterSeconds * 1000) : active[i].ResetDeadline
            };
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

            if (!connection.WorldManager.Info.HasTemporaryInventory && InventoryItems.Give(connection, drop.ItemCrc, drop.Count, materials, drop.TeachItem, perks: drop.Perks))
                Console.WriteLine($"[Challenge] {challenge.Name} loot {drop.Count} x {name}");
            else
                Console.WriteLine(Mailbox.SendItem(connection, "SHOP_SENTTOMAILPOPUP_TITLE", "SHOP_SENTTOMAILPOPUP_MESSAGE", drop.ItemCrc, drop.Count, materials, drop.TeachItem, perks: drop.Perks)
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
        {
            jobRank.CompletedJobChallengeList = [.. jobRank.CompletedJobChallengeList, challenge.Name];
            connection.Server.Queues.Refresh(connection);
        }

        if (connection.PlayerEntity.TryGetComponent<ClientTodoListComponent>(out var todoList))
            todoList.TodoTaskList = [.. todoList.TodoTaskList.Where(task => !task.JobChallenge.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))];

        Console.WriteLine($"[Challenge] {challenge.Name} complete, {challenge.Xp} XP");

        JobExperience.Award(connection, (uint)Math.Max(challenge.Xp, 0), challenge.Index);
        Features.Refresh(connection);
        SystemFriends.Refresh(connection);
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

        AdventureQuests.Finished(connection, challenge);
        QuestVendors.Finished(connection, challenge);
        QuestCompleted(connection, challenge);

        if (connection.PlayerEntity.TryGetComponent<ClientPlayernameComponent>(out var playername))
            playername.RefreshSigils(jobRank.CompletedJobChallengeList);

        JobChallenges.StartUnlockedOldCity(connection, challenge);
        JobChallenges.DropLocked(connection, challenge);
        JobChallenges.StartUnlockedBy(connection, challenge);

        if (!JobChallenges.IsInOldCity(challenge.Name))
            FtueScript.Run(connection, challenge.OnCompleted.Where(FtueScript.Knows));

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
                || !ItemMatches(filter, crc)
                || !MaterialsMatch(connection, filter, ResourcePickups.MaterialsOf(item)))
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

    private static readonly string[] StorageProps = ["Barrel_", "Crate_"];

    public static bool IsStorageProp(string name) => StorageProps.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));

    private static bool HasTag(Entity target, string tag)
        => target.TextListParameter("taglist").Contains(tag, StringComparer.OrdinalIgnoreCase)
            || tag == "GenericStorageProp" && IsStorageProp(target.Name);

    private static bool EntityMatches(JsonElement filter, Entity target)
        => Text(filter, "SelectionType") switch
        {
            "SpecificEntity" => string.Equals(Text(filter, "SpecificEntity"), target.Name, StringComparison.OrdinalIgnoreCase),
            null or "" or "EntityWithTag" => Text(filter, "EntityWithTag") is not { Length: > 0 } tag || HasTag(target, tag),
            _ => false
        };

    private static bool KillMatches(PlayerConnection connection, JsonElement check, Entity target, uint? weaponCrc, bool inOneHit)
    {
        if (!LandmarkMatches(connection, Property(check, "EntityFromLandmark"), connection.WorldManager.Landmarks.OwnerOf(target.Id)))
            return false;

        var filter = Property(check, "EntityFilter");

        if (!EntityMatches(filter, target))
            return false;

        if (Text(filter, "SelectionType") == "SpecificEntity")
            return true;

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

        if (Text(filter, "ResourceType") is { Length: > 0 } type && !ItemSortTable.IsOfType(crc, type))
            return false;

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
                && ItemMatches(filter, crc)
                && MaterialsMatch(connection, filter, ResourcePickups.MaterialsOf(item)))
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
