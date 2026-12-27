using SkySaga.Data;
using System.Linq;
using SkySaga.Game.Database;
namespace SkySaga.Game.Managers.Player;

public class PlayerInitializer(IWorldManager worldManager)
{
    private const string UncustomisedLook = "customisation_tribe_forest_human";

    private static readonly (ClientEquippedItemComponent.Slot Slot, string Item, string?[] Materials)[] InitialPlayerLoadout =
    [
        (ClientEquippedItemComponent.Slot.Head, "Armour_Explorer_Generic_PilotSuit_0_Head", ["Fabric_Brown", "Fabric_Black", "Fabric_Black", "Metal_Orange"]),
        (ClientEquippedItemComponent.Slot.Torso, "Armour_Explorer_Generic_PilotSuit_0_Torso", ["Fabric_Brown", "Fabric_Black", "Metal_Orange", null]),
        (ClientEquippedItemComponent.Slot.Arms, "Armour_Explorer_Generic_PilotSuit_0_Arms", ["Fabric_Brown", "Fabric_Black", "Metal_Orange", null]),
        (ClientEquippedItemComponent.Slot.Legs, "Armour_Explorer_Generic_PilotSuit_0_Legs", ["Fabric_Brown", "Fabric_Black", "Fabric_Brown", "Metal_Orange"]),
    ];

    private const byte BackpackSlots = 42;

    private const byte VaultSlots = 200;

    private readonly IWorldManager _worldManager = worldManager ?? throw new ArgumentNullException(nameof(worldManager));
    private IMapEntityManager _entityManager => _worldManager.EntityManager;

    public void InitializePlayer(Entity player, Guid characterId, string characterName)
    {
        ArgumentNullException.ThrowIfNull(player);

        var save = PlayerSaveStore.Load(characterId);

        if (save is { MysteryBoxPrizes.Count: > 0 })
        {
            MysteryBoxes.Settle(save, (int)ClientEquippedItemComponent.SlotCount, BackpackSlots + (int)ClientEquippedItemComponent.SlotCount);
            PlayerSaveStore.Save(characterId, save);
        }

        if (player.TryGetComponent<ClientPlayernameComponent>(out var clientPlayernameComponent))
        {
            clientPlayernameComponent.Playername = !string.IsNullOrEmpty(save?.Playername)
                ? save.Playername
                : characterName;

            clientPlayernameComponent.LearnedSigils = save?.LearnedSigils ?? [];
            clientPlayernameComponent.RefreshSigils(save?.CompletedChallenges);
            clientPlayernameComponent.CurrentSigil = PlayerSigils.Current((int?)save?.CurrentSigil, clientPlayernameComponent.OwnedSigils);
        }

        if (player.TryGetComponent<ClientOwnerComponent>(out var owner))
            owner.Owner = characterId;

        if (player.TryGetComponent<UserComponent>(out var user))
            user.CharacterUuid = characterId;

        if (player.TryGetComponent<ClientShopComponent>(out var shop))
            NpcShops.FillPlayer(shop);

        ShopPurchases.Restore(player, save);

        if (player.TryGetComponent<TagsComponent>(out var tags))
            tags.TagList = [Util.ComputeCrc32("Player")];

        if (player.TryGetComponent<ClientCharacterCustomisationComponent>(out var customisation) && save is not null)
        {
            customisation.IsCharacterCustomised = save.IsCharacterCustomised;

            if (!string.IsNullOrEmpty(save.CustomisationData))
                customisation.CustomisationData = Convert.FromBase64String(save.CustomisationData);
        }

        if (player.TryGetComponent<ClientCharacterCustomisationComponent>(out var look) && look.CustomisationData is null
            && !look.IsCharacterCustomised && CustomisationTable.TryGet(UncustomisedLook, out var defaultLook))
            look.CustomisationData = defaultLook;

        if (player.TryGetComponent<ClientSettingsComponent>(out var settings) && save?.Settings is { } saved)
        {
            settings.DisableAutoQuestTracking = saved.DisableAutoQuestTracking;
            settings.DisableSocialNotifications = saved.DisableSocialNotifications;
            settings.DisableMysteryBoxNotifications = saved.DisableMysteryBoxNotifications;
            settings.DisplayTimeMode = saved.DisplayTimeMode;
            settings.QuestTrackerSort = saved.QuestTrackerSort;
            settings.ThirdPersonCamera = saved.ThirdPersonCamera;
            settings.CameraState = saved.CameraState;
            settings.ControlFlag = saved.ControlFlag;
            settings.LastActivatedSlot = saved.LastActivatedSlot;

            if (saved.MiniMap is { } miniMap)
                settings.MiniMap = miniMap;

            foreach (var entry in (saved.Hotbar ?? []).Where(entry => !_worldManager.Info.HasTemporaryInventory
                || _worldManager.Match?.ItemLimit(Util.ComputeCrc32(entry.Item)) > 0))
                settings.SetHotbarItem(entry.Slot, entry.Hand,
                    new InventoryItemRef { Kind = ItemTable.IndexOf(entry.Item), ItemUuid = entry.ItemUuid, TeachItemCrc = entry.TeachItem, Amounts = [.. entry.Materials ?? []], DetailUuid = entry.Detail });
        }

        if (player.TryGetComponent<ClientHealthComponent>(out var clientHealthComponent))
        {
            clientHealthComponent.InitialHP = save is { InitialHP: > 0 } ? save.InitialHP : 10;
            clientHealthComponent.WholeHearts = save is { WholeHearts: > 0 } ? save.WholeHearts : 20;

            if (save is not null)
                clientHealthComponent.HalfHearts = save.HalfHearts;
        }

        if (player.TryGetComponent<SmoothedTransformComponent>(out var smoothedTransformComponent))
        {
            var savedPosition = save is { HasPosition: true } && save.PositionMap == _worldManager.Info.Id.ToString()
                ? new Vector3(save.PositionX, save.PositionY, save.PositionZ)
                : (Vector3?)null;

            if (savedPosition is { } position && SpawnFinder.IsSolidAt(_worldManager.ChunkManager, position))
            {
                var lifted = position with { Y = MathF.Floor(position.Y) + 1 };

                if (SpawnFinder.IsSolidAt(_worldManager.ChunkManager, lifted))
                {
                    Console.WriteLine($"[PlayerInitializer] Saved position {position} is inside a solid voxel - ignoring it.");
                    savedPosition = null;
                }
                else
                {
                    savedPosition = lifted;
                }
            }

            if (savedPosition is { } validPosition)
            {
                smoothedTransformComponent.Position = validPosition;
                smoothedTransformComponent.YawDegrees = save!.YawDegrees;
            }
            else
            {
                (smoothedTransformComponent.Position, smoothedTransformComponent.YawDegrees) = _worldManager.GetPlayerLandingPoint(characterId);
            }

            if (float.TryParse(Environment.GetEnvironmentVariable("SKYSAGA_SPAWN_Y"),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var spawnY))
            {
                var p = smoothedTransformComponent.Position;
                smoothedTransformComponent.Position = new Vector3(p.X, spawnY, p.Z);
                Console.WriteLine($"[PlayerInitializer] SKYSAGA_SPAWN_Y={spawnY} - spawn moved to {smoothedTransformComponent.Position}.");
            }
        }

        if (player.TryGetComponent<ClientCraftingDropSlotsComponent>(out var clientCraftingDropSlotsComponent))
            clientCraftingDropSlotsComponent.CraftingDropSlots = [0, 0];

        if (player.TryGetComponent<ClientPlayerAspectsComponent>(out var clientPlayerAspectsComponent))
        {
            var canBuild = WorldStore.CanBuild(_worldManager.Info, characterId);

            clientPlayerAspectsComponent.CanEditMap = canBuild;
            clientPlayerAspectsComponent.CanDamageEntities = true;
            clientPlayerAspectsComponent.CanDamagePlayers = GameModeTable.PlayersCanDamagePlayers(_worldManager.Info.GameMode) || _worldManager.IslandPvP.IsActive;
            clientPlayerAspectsComponent.CanCreateDevices = canBuild;
            clientPlayerAspectsComponent.CanDamageDevices = canBuild;
            clientPlayerAspectsComponent.IsDebugPlayer = true;
            clientPlayerAspectsComponent.AccountLevel = 2;
            clientPlayerAspectsComponent.Permissions = [.. PlayerAspectsComponent.DefaultPermissions];

            var premiumLeft = AccountStore.PremiumUntil(characterId) - DateTimeOffset.UtcNow;
            clientPlayerAspectsComponent.PremiumExpiryTime = premiumLeft > TimeSpan.Zero
                ? RakNet.RakNet.GetTime() + (ulong)premiumLeft.Value.TotalMilliseconds
                : 0;
        }

        if (player.TryGetComponent<ClientEmoteComponent>(out var emotes))
        {
            emotes.AvailableEmotes = [.. (save?.AvailableEmotes ?? [.. EmoteTable.ForNewPlayers])
                .Select(EmoteTable.IndexOf)
                .Where(index => index != 0)
                .Distinct()];
            emotes.KeyboundEmotes = [.. (save?.KeyboundEmotes ?? [.. player.TextListParameter("keyboundemotes")])
                .Select(name => name.Length == 0 ? (ushort)0 : EmoteTable.IndexOf(name))
                .Concat(Enumerable.Repeat((ushort)0, ClientEmoteComponent.KeyboundSlots))
                .Take(ClientEmoteComponent.KeyboundSlots)];
        }

        if (player.TryGetComponent<RecipeBookComponent>(out var recipeBook))
            recipeBook.Restore(save?.KnownRecipes ?? [.. RecipeTable.All.Where(recipe => recipe.NewPlayers).Select(recipe => recipe.Name)]);

        if (player.TryGetComponent<ClientPlayerNarrativeComponent>(out var narratives))
            narratives.NarrativesCompleted = [.. Narratives.Restore(save?.CompletedNarratives)
                .Where(name => _worldManager.Info.Kind != Data.Entities.WorldKind.Ftue || !JobChallenges.IsOldCityNarrative(name))];

        if (player.TryGetComponent<ClientJobRankComponent>(out var clientJobRankComponent))
        {
            var refreshIndex = JobChallenges.RefreshIndex(DateTime.UtcNow);
            var completed = save?.CompletedChallenges ?? JobChallenges.TutorialCompleted();

            if (save?.ChallengeRefreshIndex is { } savedIndex && savedIndex != refreshIndex)
                completed = JobChallenges.ResetDailies(completed);

            completed = [.. completed.Where(name => !AdventureQuestTable.IsAdventureQuest(name)
                && (_worldManager.Info.Kind != Data.Entities.WorldKind.Ftue || !JobChallenges.IsOldCity(name)))];

            List<ActiveJobChallenge> active = [.. (save?.ActiveChallenges ?? [])
                .Where(entry => JobChallengeTable.TryGet(entry.Name, out _) && !IslandEngagements.IsIslandQuest(entry.Name) && !AdventureQuestTable.IsAdventureQuest(entry.Name)
                    && !EndGameTable.IsObjective(entry.Name)
                    && _worldManager.Info.Kind != Data.Entities.WorldKind.Ftue)
                .Select(entry => JobChallengeProgress.Restore(new ActiveJobChallenge(entry.Name, entry.Progress) { Subjects = [.. entry.Subjects], ResetDeadline = entry.ResetDeadline }))];

            active = [.. active.Where(entry => !JobChallenges.IsFirstVisit(entry.Name))];

            if (_worldManager.Info.Kind == Data.Entities.WorldKind.CharacterCreation)
                active.AddRange(JobChallenges.FirstVisits().Select(name => new ActiveJobChallenge(name, 0)));
            else if (_worldManager.Info.Kind != Data.Entities.WorldKind.Ftue)
                completed = [.. completed.Union(JobChallenges.TutorialCompleted(), StringComparer.OrdinalIgnoreCase)];

            clientJobRankComponent.CompletedJobChallengeList = _worldManager.Info.Kind == Data.Entities.WorldKind.CharacterCreation
                ? [.. completed.Where(name => !JobChallenges.IsAfterOldCity(name))]
                : completed;
            clientJobRankComponent.ActiveJobChallengeList = active;
            var lastRefreshIndex = save?.ChallengeRefreshIndex ?? refreshIndex;

            clientJobRankComponent.NormalJobChallengeRefreshData = JobChallenges.RefreshData(lastRefreshIndex);
            clientJobRankComponent.MasterJobChallengeRefreshData = JobChallenges.RefreshData(lastRefreshIndex);

            var ranks = (save?.Jobs ?? [])
                .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First().Rank, StringComparer.OrdinalIgnoreCase);

            var tutorialRestarts = _worldManager.Info.Kind == Data.Entities.WorldKind.Ftue
                && save?.CompletedChallenges is { } finished
                && !finished.Contains(JobChallenges.OldCityComplete, StringComparer.OrdinalIgnoreCase);

            clientJobRankComponent.JobList = [.. JobTable.All
                .Where(job => !job.Hidden)
                .Select(job =>
                {
                    var saved = tutorialRestarts ? null : save?.Jobs.FirstOrDefault(entry => entry.Name.Equals(job.Name, StringComparison.OrdinalIgnoreCase));

                    List<string> Offers(bool master) => saved?.Available is { } offers && save?.ChallengeRefreshIndex == refreshIndex
                        ? JobChallenges.KeepOffered(job, offers, ranks, completed, active, master)
                        : JobChallenges.RollDailies(job, ranks, completed, active, master);

                    return new JobProgress(job.Name, saved?.Rank ?? 0, saved?.Experience ?? 0, saved?.PrestigeRank ?? 0)
                    {
                        NormalAvailable = Offers(false),
                        MasterAvailable = Offers(true)
                    };
                })];
            clientJobRankComponent.QuestsForEntityList = JobChallenges.OffersFor(_entityManager, clientJobRankComponent.JobList);

            if (player.TryGetComponent<ClientTodoListComponent>(out var todoList))
                todoList.TodoTaskList = JobChallenges.TodoTasksFor(active, (save?.ActiveChallenges ?? [])
                    .GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.First().TodoTimestamp, StringComparer.OrdinalIgnoreCase));
        }

        if (player.TryGetComponent<ClientFeatureUnlockComponent>(out var features))
            features.UnlockedFeatures = Features.For(_worldManager.Info.Kind, player.TryGetComponent<ClientJobRankComponent>(out var featureRank) ? featureRank : null);

        if (player.TryGetComponent<ClientWalletComponent>(out var clientWalletComponent))
        {
            foreach (var currency in save?.Currencies ?? [])
            {
                if (StartingCurrencies.Any(entry => Util.ComputeCrc32(entry.Currency) == currency.NameHash))
                    clientWalletComponent.WalletCurrency.CurrencyList.Add(new WalletData.CurrencyData
                    {
                        NameHash = currency.NameHash,
                        Value = currency.Value
                    });
            }

            foreach (var (currency, amount) in StartingCurrencies)
            {
                if (!clientWalletComponent.WalletCurrency.CurrencyList.Any(entry => entry.NameHash == Util.ComputeCrc32(currency)))
                    clientWalletComponent.WalletCurrency.CurrencyList.Add(new WalletData.CurrencyData { NameHash = Util.ComputeCrc32(currency), Value = amount });
            }
        }

        if (player.TryGetComponent<ClientInventoryComponent>(out var clientInventoryComponent))
        {
            clientInventoryComponent.MaxInventorySlots = BackpackSlots;
            clientInventoryComponent.InventoryEntityList = [.. Enumerable.Repeat(0, clientInventoryComponent.SlotTotal)];

            if (Environment.GetEnvironmentVariable("SKYSAGA_NO_INVENTORY") == "1")
            {
            }
            else if (save?.IsCharacterCustomised != true)
            {
            }
            else if (_worldManager.Info.HasTemporaryInventory)
            {
                FillTemporaryInventory(player, clientInventoryComponent, save.Inventory);
            }
            else if (save is { Inventory.Count: > 0 })
            {
                foreach (var entry in save.Inventory)
                {
                    if (entry.Slot < 0 || entry.Slot >= clientInventoryComponent.SlotTotal)
                        continue;

                    CreateAndEquipInventoryItem(clientInventoryComponent, entry.Slot, entry.NameHash, entry.Count, entry.ItemUuid, entry.Materials, entry.Durability, entry.TeachItem, entry.IslandId, entry.Perks);
                }

                EnsureItem(clientInventoryComponent, save.Inventory, "Tool_Explorer_Generic_Pickaxe_1");
            }
            else
            {
                CreateAndEquipInventoryItem(clientInventoryComponent, (int)ClientEquippedItemComponent.Slot.Head, "Armour_Explorer_Generic_Medium_1_Head");
                CreateAndEquipInventoryItem(clientInventoryComponent, (int)ClientEquippedItemComponent.Slot.Torso, "Armour_Explorer_Generic_Medium_1_Torso");
                CreateAndEquipInventoryItem(clientInventoryComponent, (int)ClientEquippedItemComponent.Slot.Legs, "Armour_Explorer_Generic_Medium_1_Legs");
                CreateAndEquipInventoryItem(clientInventoryComponent, (int)ClientEquippedItemComponent.Slot.Arms, "Armour_Explorer_Generic_Medium_1_Arms");

                CreateAndEquipInventoryItem(clientInventoryComponent, 9, "Dirt", 10);
                CreateAndEquipInventoryItem(clientInventoryComponent, 10, "Tool_Explorer_Generic_Torch", 10);
                CreateAndEquipInventoryItem(clientInventoryComponent, 11, "Anvil_2x1x1", 1);
                CreateAndEquipInventoryItem(clientInventoryComponent, 13, "Camp_Fire", 1);
                CreateAndEquipInventoryItem(clientInventoryComponent, 14, "Weapon_Forest_Royalist_Dagger_0", 1);
                CreateAndEquipInventoryItem(clientInventoryComponent, 15, "Weapon_Forest_Royalist_Sword_0", 1);
                CreateAndEquipInventoryItem(clientInventoryComponent, 16, "Tool_Explorer_Generic_Pickaxe_0", 1);
                CreateAndEquipInventoryItem(clientInventoryComponent, 12, "Tool_Explorer_Generic_Pickaxe_1", 1);

                CreateAndEquipInventoryItem(clientInventoryComponent, 17, "Stone", 10);
                CreateAndEquipInventoryItem(clientInventoryComponent, 18, "Clay", 10);

                CreateAndEquipInventoryItem(clientInventoryComponent, 19, "Flint_and_Tinder", 1);
            }

            if (save?.IsCharacterCustomised != true)
                foreach (var (slot, item, materials) in InitialPlayerLoadout)
                    CreateAndEquipInventoryItem(clientInventoryComponent, (int)slot, Util.ComputeCrc32(item), 1, null,
                        [.. materials.Select(name => name is null ? null : (uint?)Util.ComputeCrc32(name))]);

            CreateVault(clientInventoryComponent);

            if (player.TryGetComponent<ClientKnowledgeComponent>(out var knowledge))
            {
                knowledge.ResourceKnowledgeList = [.. (save?.KnownResources ?? []).Select(entry => new ResourceKnowledge(entry.NameHash, entry.Materials))];
                ResourceEncounters.Learn(_entityManager, player);
            }

            if (player.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
            {
                EquipArmourFromInventory(clientInventoryComponent, equipped);
                HoldItem(clientInventoryComponent, equipped, ClientEquippedItemComponent.Slot.LeftHand, save?.Settings?.HeldLeft, save?.Settings?.HeldLeftSlot);
                HoldItem(clientInventoryComponent, equipped, ClientEquippedItemComponent.Slot.RightHand, save?.Settings?.HeldRight, save?.Settings?.HeldRightSlot);
            }

            if (player.TryGetComponent<ClientSettingsComponent>(out var hotbarSettings))
            {
                if (_worldManager.Info.IsStudio)
                {
                }
                else if (save?.Settings?.Hotbar is null && _worldManager.Match is null)
                    FillDefaultHotbar(clientInventoryComponent, hotbarSettings);
                else
                    AttachHotbarItems(clientInventoryComponent, hotbarSettings);
            }
        }

        Mailbox.Restore(_entityManager, player, save?.Mails ?? []);

        if (save is null)
            PlayerSaveStore.Save(characterId, CaptureSaveData(player));
    }

    public PlayerSaveData CaptureSaveData(Entity player)
    {
        ArgumentNullException.ThrowIfNull(player);

        var data = new PlayerSaveData { Mails = Mailbox.Capture(_entityManager, player) };

        if (player.TryGetComponent<ClientPlayerNarrativeComponent>(out var narratives))
            data.CompletedNarratives = narratives.NarrativesCompleted;

        if (player.TryGetComponent<ClientPlayernameComponent>(out var clientPlayernameComponent))
        {
            data.Playername = clientPlayernameComponent.Playername;
            data.LearnedSigils = clientPlayernameComponent.LearnedSigils;
        }

        if (player.TryGetComponent<ClientCharacterCustomisationComponent>(out var customisation))
        {
            data.IsCharacterCustomised = customisation.IsCharacterCustomised;
            data.CustomisationData = customisation.IsCharacterCustomised && customisation.CustomisationData is { } bytes ? Convert.ToBase64String(bytes) : null;
        }

        if (player.TryGetComponent<ClientPlayernameComponent>(out var playername))
            data.CurrentSigil = playername.CurrentSigil;

        data.ShopPurchases = ShopPurchases.Save(player);

        if (player.TryGetComponent<ClientEmoteComponent>(out var emotes))
        {
            data.AvailableEmotes = [.. emotes.AvailableEmotes.Select(EmoteTable.NameOf)];
            data.KeyboundEmotes = [.. emotes.KeyboundEmotes.Select(EmoteTable.NameOf)];
        }

        if (player.TryGetComponent<RecipeBookComponent>(out var recipeBook))
            data.KnownRecipes = recipeBook.Names();

        if (player.TryGetComponent<ClientKnowledgeComponent>(out var knowledge))
            data.KnownResources = [.. knowledge.ResourceKnowledgeList
                .Select(entry => new PlayerSaveData.KnownResourceEntry { NameHash = entry.Resource, Materials = [.. entry.Materials] })];

        if (player.TryGetComponent<ClientSettingsComponent>(out var settings))
        {
            data.Settings = new PlayerSaveData.SettingsEntry
            {
                DisableAutoQuestTracking = settings.DisableAutoQuestTracking,
                DisableSocialNotifications = settings.DisableSocialNotifications,
                DisableMysteryBoxNotifications = settings.DisableMysteryBoxNotifications,
                DisplayTimeMode = settings.DisplayTimeMode,
                QuestTrackerSort = settings.QuestTrackerSort,
                ThirdPersonCamera = settings.ThirdPersonCamera,
                CameraState = settings.CameraState,
                ControlFlag = settings.ControlFlag,
                LastActivatedSlot = settings.LastActivatedSlot,
                MiniMap = settings.MiniMap,
                Hotbar = [.. settings.HotbarItems
                    .Select((item, i) => (item, i))
                    .Where(x => x.item is not null)
                    .Select(x => new PlayerSaveData.HotbarEntry
                    {
                        Slot = (uint)x.i / 2,
                        Hand = (uint)x.i % 2,
                        Item = ItemTable.NameOf(x.item!.Kind),
                        ItemUuid = x.item.ItemUuid,
                        TeachItem = x.item.TeachItemCrc,
                        Materials = [.. x.item.Amounts],
                        Detail = x.item.DetailUuid,
                    })],
            };

            if (player.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
            {
                data.Settings.HeldLeft = equipped.EquippedItemUuids[(int)ClientEquippedItemComponent.Slot.LeftHand];
                data.Settings.HeldRight = equipped.EquippedItemUuids[(int)ClientEquippedItemComponent.Slot.RightHand];

                if (player.TryGetComponent<ClientInventoryComponent>(out var held))
                {
                    data.Settings.HeldLeftSlot = ItemIdentity.SlotOf(_entityManager, held, equipped.RefOf((int)ClientEquippedItemComponent.Slot.LeftHand)) is >= 0 and var left ? left : null;
                    data.Settings.HeldRightSlot = ItemIdentity.SlotOf(_entityManager, held, equipped.RefOf((int)ClientEquippedItemComponent.Slot.RightHand)) is >= 0 and var right ? right : null;
                }
            }
        }

        if (player.TryGetComponent<SmoothedTransformComponent>(out var smoothedTransformComponent))
        {
            data.HasPosition = true;
            data.PositionMap = _worldManager.Info.Id.ToString();
            data.PositionX = smoothedTransformComponent.Position.X;
            data.PositionY = smoothedTransformComponent.Position.Y;
            data.PositionZ = smoothedTransformComponent.Position.Z;
            data.YawDegrees = smoothedTransformComponent.YawDegrees;
        }

        if (player.TryGetComponent<ClientHealthComponent>(out var clientHealthComponent))
        {
            data.InitialHP = clientHealthComponent.InitialHP;
            data.WholeHearts = clientHealthComponent.WholeHearts;
            data.HalfHearts = clientHealthComponent.HalfHearts;
        }

        if (player.TryGetComponent<ClientJobRankComponent>(out var clientJobRankComponent))
        {
            data.Jobs = [.. clientJobRankComponent.JobList.Select(job => new PlayerSaveData.JobEntry
            {
                Name = job.Job,
                Rank = job.Rank,
                Experience = job.Experience,
                PrestigeRank = job.PrestigeRank,
                Available = [.. job.NormalAvailable, .. job.MasterAvailable]
            })];
            data.CompletedChallenges = clientJobRankComponent.CompletedJobChallengeList;
            data.ChallengeRefreshIndex = clientJobRankComponent.NormalJobChallengeRefreshData.ActiveRefreshIndex;
            var todoTasks = player.TryGetComponent<ClientTodoListComponent>(out var todoList) ? todoList.TodoTaskList : [];

            data.ActiveChallenges = [.. clientJobRankComponent.ActiveJobChallengeList.Select(challenge => new PlayerSaveData.ActiveChallengeEntry
            {
                Name = challenge.Name,
                Progress = challenge.Progress,
                Subjects = [.. challenge.Subjects],
                ResetDeadline = challenge.ResetDeadline,
                TodoTimestamp = todoTasks.FirstOrDefault(task => task.JobChallenge.Equals(challenge.Name, StringComparison.OrdinalIgnoreCase))?.Timestamp ?? 0
            })];
        }

        if (player.TryGetComponent<ClientWalletComponent>(out var clientWalletComponent))
        {
            foreach (var currency in clientWalletComponent.WalletCurrency.CurrencyList)
            {
                if (!currency.NameHash.HasValue)
                    continue;

                data.Currencies.Add(new PlayerSaveData.CurrencyEntry
                {
                    NameHash = currency.NameHash.Value,
                    Value = currency.Value
                });
            }
        }

        if (player.TryGetComponent<ClientInventoryComponent>(out var clientInventoryComponent))
        {
            for (var slot = 0; slot < clientInventoryComponent.InventoryEntityList.Count; slot++)
            {
                var entityId = clientInventoryComponent.InventoryEntityList[slot];

                if (entityId == 0)
                    continue;

                if (!_entityManager.TryGetEntity(entityId, out var itemEntity))
                    continue;

                if (!itemEntity.TryGetComponent<InventoryItemComponent>(out var inventoryItemComponent))
                    continue;

                if (!inventoryItemComponent.InventorySlotData.Name.HasValue)
                    continue;

                data.Inventory.Add(new PlayerSaveData.InventoryEntry
                {
                    Slot = slot,
                    NameHash = inventoryItemComponent.InventorySlotData.Name.Value,
                    Count = inventoryItemComponent.InventorySlotData.Count,
                    ItemUuid = inventoryItemComponent.InventorySlotData.ItemUUID,
                    Materials = itemEntity.TryGetComponent<MaterialCompositionComponent>(out var composition) && composition.MaterialList.Length > 0
                        ? composition.MaterialList
                        : null,
                    Durability = ItemWear.DurabilityOf(itemEntity),
                    Perks = ItemPerks.Of(itemEntity),
                    TeachItem = inventoryItemComponent.TeachItemCrc,
                    IslandId = IslandPromoters.IslandOf(itemEntity)
                });
            }
        }

        if (_worldManager.Info.HasTemporaryInventory && player.TryGetComponent<UserComponent>(out var user) && user.CharacterUuid is { } characterId && PlayerSaveStore.Load(characterId) is { } outside)
        {
            data.Inventory = outside.Inventory;
            data.KnownResources = outside.KnownResources;

            if (data.Settings is not null)
            {
                data.Settings.Hotbar = outside.Settings?.Hotbar;
                data.Settings.HeldLeft = outside.Settings?.HeldLeft;
                data.Settings.HeldRight = outside.Settings?.HeldRight;
                data.Settings.HeldLeftSlot = outside.Settings?.HeldLeftSlot;
                data.Settings.HeldRightSlot = outside.Settings?.HeldRightSlot;
            }
        }

        return data;
    }

    private void FillTemporaryInventory(Entity player, ClientInventoryComponent inventory, List<PlayerSaveData.InventoryEntry> saved)
    {
        foreach (var entry in saved.Where(entry => entry.Slot >= 0 && entry.Slot < inventory.SlotTotal && LimitOf(entry.NameHash) > 0))
            CreateAndEquipInventoryItem(inventory, entry.Slot, entry.NameHash, Math.Min(entry.Count, LimitOf(entry.NameHash)), entry.ItemUuid, entry.Materials, entry.Durability, entry.TeachItem, entry.IslandId, entry.Perks);

        uint slot = 0;

        foreach (var added in _worldManager.Info.IsStudio ? BlueprintRules.Data.AddItems : [])
        {
            var free = inventory.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount);
            var materials = added.Materials.Select(name => name is null ? null : (uint?)Util.ComputeCrc32(name)).ToArray();

            if (free < 0 || CreateAndEquipInventoryItem(inventory, free, Util.ComputeCrc32(added.Item), materials: materials) is not { } item
                || !item.TryGetComponent<InventoryItemComponent>(out var component) || !player.TryGetComponent<ClientSettingsComponent>(out var settings))
                continue;

            settings.SetHotbarItem(slot++, 1, new InventoryItemRef
            {
                Kind = ItemTable.IndexOf(Util.ComputeCrc32(added.Item)),
                Amounts = [.. ResourcePickups.MaterialsOf(item)],
                ItemUuid = Guid.TryParse(component.InventorySlotData.ItemUUID, out var uuid) ? uuid : null
            });
        }
    }

    private int LimitOf(uint itemCrc)
        => _worldManager.Match?.ItemLimit(itemCrc) ?? (BlueprintRules.IsKept(itemCrc) ? int.MaxValue : 0);

    private void FillDefaultHotbar(ClientInventoryComponent inventory, ClientSettingsComponent settings)
    {
        for (var position = 0; position < Math.Min(inventory.InventoryEntityList.Count, (int)ClientEquippedItemComponent.SlotCount); position++)
        {
            var entityId = inventory.InventoryEntityList[position];

            if (entityId == 0
                || !_entityManager.TryGetEntity(entityId, out var itemEntity)
                || !itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
                || item.InventorySlotData.Name is not { } crc)
                continue;

            var index = ItemTable.IndexOf(crc);
            var name = ItemTable.NameOf(index);

            (uint Slot, uint Hand)? place = name switch
            {
                _ when name.StartsWith("Weapon_", StringComparison.Ordinal) && name.Contains("_Sword_") => (0u, 1u),
                _ when name.Contains("_Pickaxe", StringComparison.Ordinal) => (1u, 1u),
                _ when name.EndsWith("_Torch", StringComparison.Ordinal) => (2u, 0u),
                "Dirt" => (3u, 1u),
                _ => null,
            };

            if (place is not { } p)
                continue;

            settings.SetHotbarItem(p.Slot, p.Hand, new InventoryItemRef
            {
                Kind = index,
                Amounts = itemEntity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? [.. composition.MaterialList] : [],
                ItemUuid = Guid.TryParse(item.InventorySlotData.ItemUUID, out var uuid) ? uuid : null,
            });
        }
    }

    private void AttachHotbarItems(ClientInventoryComponent inventory, ClientSettingsComponent settings)
    {
        var itemsByUuid = new Dictionary<Guid, (uint?[] Materials, uint? TeachItem, Guid? Detail)>();
        var stacks = new Dictionary<ushort, InventoryItemRef>();

        foreach (var entityId in inventory.InventoryEntityList)
        {
            if (entityId != 0
                && _entityManager.TryGetEntity(entityId, out var itemEntity)
                && itemEntity.TryGetComponent<InventoryItemComponent>(out var item))
            {
                if (ItemIdentity.UuidOf(item) is { } uuid)
                    itemsByUuid[uuid] = (ResourcePickups.MaterialsOf(itemEntity), item.TeachItemCrc, InventoryItemRef.DetailOf(itemEntity));
                else
                    stacks.TryAdd(ItemTable.IndexOf(item.InventorySlotData.Name ?? 0), ItemIdentity.RefOf(itemEntity, item));
            }
        }

        var items = (InventoryItemRef?[])settings.HotbarItems.Clone();

        for (var i = 0; i < items.Length; i++)
        {
            if (items[i] is not { } item)
                continue;

            if (item.ItemUuid is { } uuid && itemsByUuid.TryGetValue(uuid, out var owned))
            {
                item.Amounts = [.. owned.Materials];
                item.TeachItemCrc = owned.TeachItem;
                item.DetailUuid = owned.Detail;
            }
            else if (item.ItemUuid is not null && !ItemIdentity.HasUuid(Util.ComputeCrc32(ItemTable.NameOf(item.Kind))))
            {
                items[i] = stacks.GetValueOrDefault(item.Kind);
            }
            else if (item.TeachItemCrc is null && TeacherItems.NeedsTeachItem(ItemTable.NameOf(item.Kind)))
            {
                items[i] = null;
            }
        }

        settings.HotbarItems = items;
    }

    public void EquipArmour(Entity player)
    {
        if (player.TryGetComponent<ClientInventoryComponent>(out var inventory) && player.TryGetComponent<ClientEquippedItemComponent>(out var equipped))
            EquipArmourFromInventory(inventory, equipped);
    }

    private void EquipArmourFromInventory(ClientInventoryComponent inventory, ClientEquippedItemComponent equipped)
    {
        PutArmourInItsSlots(inventory);

        var items = new ushort[ClientEquippedItemComponent.SlotCount];
        var uuids = new Guid?[ClientEquippedItemComponent.SlotCount];
        var materialLists = new uint?[ClientEquippedItemComponent.SlotCount][];

        for (var position = 0; position < Math.Min(inventory.InventoryEntityList.Count, (int)ClientEquippedItemComponent.SlotCount); position++)
        {
            var entityId = inventory.InventoryEntityList[position];

            if (ArmourSlotOf(entityId) is not { } slot || (int)slot != position
                || !_entityManager.TryGetEntity(entityId, out var itemEntity)
                || !itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
                || item.InventorySlotData.Name is not { } crc)
                continue;

            items[position] = ItemTable.IndexOf(crc);
            uuids[position] = Guid.TryParse(item.InventorySlotData.ItemUUID, out var uuid) ? uuid : null;
            materialLists[position] = itemEntity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];
        }

        equipped.EquippedItemMaterials = materialLists;
        equipped.EquippedItems = items;
        equipped.EquippedItemUuids = uuids;
    }

    private void HoldItem(ClientInventoryComponent inventory, ClientEquippedItemComponent equipped, ClientEquippedItemComponent.Slot hand, Guid? held, int? heldSlot)
    {
        if (held is null && heldSlot is null)
            return;

        for (var slot = 0; slot < inventory.InventoryEntityList.Count; slot++)
        {
            var entityId = inventory.InventoryEntityList[slot];

            if (entityId == 0
                || !_entityManager.TryGetEntity(entityId, out var itemEntity)
                || !itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
                || item.InventorySlotData.Name is not { } crc
                || (held is null ? slot != heldSlot : ItemIdentity.UuidOf(item) != held))
                continue;

            equipped.SetSlot((uint)hand, ItemTable.IndexOf(crc), ItemIdentity.UuidOf(item), ResourcePickups.MaterialsOf(itemEntity), item.TeachItemCrc, InventoryItemRef.DetailOf(itemEntity));
            return;
        }
    }

    public int? BlockInHand(Entity player, ClientEquippedItemComponent.Slot hand)
        => player.TryGetComponent<ClientEquippedItemComponent>(out var equipped) && equipped.EquippedItems[(int)hand] is not 0 and var item
            ? BlockCrcMapping.GetBlockId(Util.ComputeCrc32(ItemTable.NameOf(item)), equipped.EquippedItemMaterials[(int)hand] ?? [])
            : null;

    private void PutArmourInItsSlots(ClientInventoryComponent inventory)
    {
        var list = new List<int>(inventory.InventoryEntityList);

        for (var position = (int)ClientEquippedItemComponent.Slot.Head; position < Math.Min(list.Count, (int)ClientEquippedItemComponent.SlotCount); position++)
        {
            if (ArmourSlotOf(list[position]) is not { } slot || (int)slot == position || (int)slot >= list.Count
                || ArmourSlotOf(list[(int)slot]) == slot)
                continue;

            (list[(int)slot], list[position]) = (list[position], list[(int)slot]);
            position--;
        }

        inventory.InventoryEntityList = list;
    }

    private ClientEquippedItemComponent.Slot? ArmourSlotOf(int entityId)
    {
        if (entityId == 0
            || !_entityManager.TryGetEntity(entityId, out var itemEntity)
            || !itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
            || item.InventorySlotData.Name is not { } crc)
            return null;

        var name = ItemTable.NameOf(ItemTable.IndexOf(crc));

        if (!name.StartsWith("Armour_", StringComparison.Ordinal))
            return null;

        return name switch
        {
            _ when name.EndsWith("_Head", StringComparison.Ordinal) => ClientEquippedItemComponent.Slot.Head,
            _ when name.EndsWith("_Torso", StringComparison.Ordinal) => ClientEquippedItemComponent.Slot.Torso,
            _ when name.EndsWith("_Legs", StringComparison.Ordinal) => ClientEquippedItemComponent.Slot.Legs,
            _ when name.EndsWith("_Arms", StringComparison.Ordinal) => ClientEquippedItemComponent.Slot.Arms,
            _ => null,
        };
    }

    private static readonly (string Currency, int Amount)[] StartingCurrencies = [("Coins", 10000), ("SkySagaHardCurrency", 500), ("CrafterCurrency", 1000), ("ExplorerCurrency", 1000), ("GladiatorCurrency", 1000)];

    private void EnsureItem(ClientInventoryComponent inventory, List<PlayerSaveData.InventoryEntry> saved, string itemName)
    {
        var crc = Util.ComputeCrc32(itemName);

        if (saved.Any(e => e.NameHash == crc))
            return;

        var free = inventory.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount);

        if (free >= 0)
            CreateAndEquipInventoryItem(inventory, free, crc);
    }

    private void CreateVault(ClientInventoryComponent inventory)
    {
        if (!_entityManager.TryCreateEntity("VaultInventory", out var vault)
            || !vault.TryGetComponent<ClientInventoryComponent>(out var vaultInventory))
            return;

        vaultInventory.MaxInventorySlots = VaultSlots;
        vaultInventory.InventoryEntityList = [.. Enumerable.Repeat(0, vaultInventory.SlotTotal)];
        inventory.VaultInventoryEntity = vault.Id;
    }

    private void CreateAndEquipInventoryItem(ClientInventoryComponent inventory, int slot, string itemName, int count = 1)
        => CreateAndEquipInventoryItem(inventory, slot, Util.ComputeCrc32(itemName), count);

    private Entity? CreateAndEquipInventoryItem(ClientInventoryComponent inventory, int slot, uint nameHash, int count = 1, string? itemUuid = null, uint?[]? materials = null, uint? durability = null, uint? teachItem = null, Guid? islandId = null, uint[]? perks = null)
    {
        var item = CreateInventoryItem(nameHash, count, itemUuid, materials, durability, teachItem, islandId, perks);

        if (item is not null)
            inventory.InventoryEntityList[slot] = item.Id;

        return item;
    }

    public Entity? CreateInventoryItem(uint nameHash, int count, string? itemUuid = null, uint?[]? materialOverrides = null, uint? durability = null, uint? teachItem = null, Guid? islandId = null, uint[]? perks = null)
        => CreateInventoryItem(_entityManager, nameHash, count, itemUuid, materialOverrides, durability, teachItem, islandId, perks: perks);

    public static Entity? CreateInventoryItem(IMapEntityManager entityManager, uint nameHash, int count, string? itemUuid = null, uint?[]? materialOverrides = null, uint? durability = null, uint? teachItem = null, Guid? islandId = null, bool unlimited = false, uint[]? perks = null)
    {
        perks ??= ItemPerks.Roll(nameHash);

        var durable = DurabilityTable.TryGetMax(nameHash, out var durabilityMax);
        var materialsAllowed = Environment.GetEnvironmentVariable("SKYSAGA_NO_MATERIALS") != "1";
        var materials = MaterialsFor(nameHash, materialOverrides);

        var hasMaterials = materials.Length > 0 && materialsAllowed;

        var entityType = ItemEntityTable.TryGet(nameHash, out var own) ? own.EntityType : (durable, hasMaterials) switch
        {
            (true, true) => "MaterialDurableInventoryItem",
            (false, true) => "MaterialBasedInventoryItem",
            (true, false) => "DurableInventoryItem",
            _ => "BasicInventoryItem"
        };

        if (entityManager.TryCreateEntity(entityType, out var item))
        {
            if (hasMaterials && item.TryGetComponent<MaterialCompositionComponent>(out var composition))
                composition.MaterialList = materials;

            if (ItemTagTable.TryGet(nameHash, out var itemTags) && item.TryGetComponent<TagsComponent>(out var tagsComponent))
                tagsComponent.TagList = itemTags;

            if (durable && item.TryGetComponent<ClientDurabilityComponent>(out var wear))
            {
                wear.DurabilityMax = ItemPerks.DurabilityWith(durabilityMax, perks);
                wear.Durability = Math.Min(durability ?? wear.DurabilityMax, wear.DurabilityMax);
            }

            ItemPerks.Set(item, perks);

            if (item.TryGetComponent<ClientHomeIslandReferenceComponent>(out var reference))
                reference.IslandUuid = islandId;

            if (item.TryGetComponent<MysteryCraftingPropertiesComponent>(out var crafted))
                crafted.Reference = islandId;

            if (item.TryGetComponent<BlueprintDataStoreComponent>(out var blueprint))
                blueprint.Project = BlueprintProject.Load(islandId);

            if (item.TryGetComponent<InventoryItemComponent>(out var inventoryItemComponent))
            {
                inventoryItemComponent.InventorySlotData.Name = nameHash;
                inventoryItemComponent.TeachItemCrc = RecipeVariantTable.Resolve(teachItem) ?? own?.TeachItemCrc;
                inventoryItemComponent.InventorySlotData.Count = unlimited ? StackLimitTable.Get(nameHash) : count;
                inventoryItemComponent.InventorySlotData.IsUnlimited = unlimited;
                inventoryItemComponent.InventorySlotData.ItemUUID = ItemIdentity.HasUuid(nameHash) ? itemUuid ?? Util.NewGuid() : null;
            }
        }

        return item;
    }

    public static uint?[] MaterialsFor(uint nameHash, uint?[]? overrides)
    {
        var materials = MaterialTable.TryGet(nameHash, out var defaults) ? defaults : [];

        return overrides is null ? materials : WithOverrides(materials, overrides);
    }

    private static uint?[] WithOverrides(uint?[] materials, uint?[] overrides)
    {
        var length = Math.Max(materials.Length, Array.FindLastIndex(overrides, material => material is not null) + 1);
        var result = new uint?[length];

        for (var i = 0; i < length; i++)
            result[i] = i < overrides.Length && overrides[i] is { } material ? material : i < materials.Length ? materials[i] : null;

        return result;
    }
}
