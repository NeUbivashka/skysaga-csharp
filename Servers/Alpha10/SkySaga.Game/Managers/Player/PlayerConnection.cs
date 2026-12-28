using System.Linq;
using SkySaga.Game.Database;
using SkySaga.Game.Packets;

namespace SkySaga.Game.Managers.Player;

public class PlayerConnection
{
    private readonly Server _server;

    public readonly RakNetGUID Guid;

    public WorldInstance? World { get; private set; }
    public Entity PlayerEntity { get; private set; } = null!;
    public IWorldManager WorldManager => World!.Manager;
    public PlayerConnectionManager PlayerConnectionManager => World!.Connections;
    public PlayerInitializer PlayerInitializer => World!.PlayerInitializer;
    public AiManager Ai => World!.Ai;
    public Server Server => _server;
    public string? GameHost { get; set; }
    public bool HasEnteredGameplay { get; set; }
    public bool HasLeftForAnotherWorld { get; set; }
    public List<int>? InventoryCheckedForResources { get; set; }
    public DateTime GroupNoticeShownUtc { get; set; }
    public DateTime? GroupPresenceDueUtc { get; set; }
    private bool _groupKnowsDead;

    public int? LeftHandBlockId { get; set; }
    public int? RightHandBlockId { get; set; }

    public DateTime LastFallRespawn { get; set; }
    public HashSet<string> InsideAreas { get; } = [];

    public List<DelayedFtueAction> DelayedFtueActions { get; } = [];
    public List<Landmark>? InsideLandmarks { get; set; }
    public float MetresTravelled { get; set; }
    public DateTime FriendsCheckDueUtc { get; set; }
    public DateTime PhotoLikesCheckDueUtc { get; set; }
    public DateTime EquipmentCheckDueUtc { get; set; }

    public int? LastUsedItemId { get; set; }

    public uint ShopRefreshIndex { get; set; }

    public DateTime? ReturnHomeDueUtc { get; set; }

    public MysteryBoxOpening? OpeningMysteryBox { get; set; }

    public DateTime NearbyPlayersCountedAt { get; set; }

    public string? CurrentVideoFileName { get; set; }

    public Guid? ClientCharacterUuid { get; set; }

    public Guid? AccountId { get; set; }

    public string? AccountName { get; set; }

    public PlayerConnection(Server server, RakNetGUID guid)
    {
        _server = server ?? throw new ArgumentNullException(nameof(server));

        Guid = guid;
    }

    public void Join(WorldInstance world)
    {
        world.Manager.EntityManager.TryCreateEntity("Player", out var player);

        ArgumentNullException.ThrowIfNull(player);

        PlayerEntity = player;

        if (player.TryGetComponent<ClientHealthComponent>(out var health))
        {
            health.Damaged = () => JobChallengeProgress.Damaged(this);
            health.Healed = () => JobChallengeProgress.Healed(this);
        }

        InsideLandmarks = null;
        World = world;
        world.Join(this);
    }

    public void OnDisconnected()
    {
        if (World is not { } world)
            return;

        SaveState();

        if (IsPlayerInitialized)
            GameEvents.Record("player.leave", world.Info.Id, CharacterId);

        if (CharacterId is { } characterId)
            WorldStore.SetOffline(characterId, world.Info.Id);

        world.Leave(this);
        Groups.Left(this);
        _server.Queues.Disconnected(this);

        var removedItems = 0;

        if (PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
        {
            if (inventory.VaultInventoryEntity != 0)
            {
                WorldManager.EntityManager.RemoveEntity(inventory.VaultInventoryEntity);

                PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = inventory.VaultInventoryEntity });
            }

            foreach (var itemId in inventory.InventoryEntityList)
            {
                if (itemId == 0)
                    continue;

                WorldManager.EntityManager.RemoveEntity(itemId);

                PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = itemId });

                removedItems++;
            }
        }

        foreach (var mailId in Mailbox.EntitiesOf(PlayerEntity).ToList())
        {
            if (!WorldManager.EntityManager.TryGetEntity(mailId, out var mail) || !mail.TryGetComponent<ClientInventoryComponent>(out var attachments))
                continue;

            foreach (var id in attachments.InventoryEntityList.Where(id => id != 0).Append(mailId))
            {
                WorldManager.EntityManager.RemoveEntity(id);
                PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = id });
            }
        }

        WorldManager.EntityManager.RemoveEntity(PlayerEntity);

        var entityRemoved = new EntityRemoved
        {
            Id = PlayerEntity.Id
        };

        PlayerConnectionManager.BroadcastToAll(entityRemoved);

        Console.WriteLine($"[PlayerConnection] Disconnected guid={Guid.g}: removed player entity "
            + $"{PlayerEntity.Id} and {removedItems} inventory item(s).");
    }

    public bool IsPlayerInitialized { get; set; }

    public void SaveState()
    {
        if (!IsPlayerInitialized || CharacterId is not { } characterId)
            return;

        var data = PlayerInitializer.CaptureSaveData(PlayerEntity);

        data.YawDegrees = LookYaw;
        data.LookPitch = LookPitch;
        MysteryBoxes.HideOpenedBox(this, data);

        PlayerSaveStore.Save(characterId, data);
    }

    public bool ProcessPacket(PacketId packetId, BitStream bitStream)
    {
        if (World is null && packetId is not (PacketId.ClientConnected or PacketId.QuitGame))
        {
            Console.WriteLine($"[PlayerConnection] {Guid.g:X} sent {packetId} before joining a world; ignored.");
            return true;
        }

        if (ControlPackets.Contains(packetId) && IsDown)
            return true;

        return packetId switch
        {
            PacketId.QuitGame => QuitGame.Handle(this, bitStream),
            PacketId.ResourceCheck => ResourceCheck.Handle(this, bitStream),
            PacketId.ClientConnected => ClientConnected.Handle(this, bitStream),
            PacketId.SetUserToken => SetUserToken.Handle(this, bitStream),
            PacketId.ClientReadyToSync => ClientReadyToSync.Handle(this, bitStream),
            PacketId.ClientReadyToPlay => ClientReadyToPlay.Handle(this, bitStream),
            PacketId.ClientInitialSyncFinished => ClientInitialSyncFinished.Handle(this, bitStream),
            PacketId.InventoryItemSwap => InventoryItemSwap.Handle(this, bitStream),
            PacketId.ExecuteEntityAction => ExecuteEntityAction.Handle(this, bitStream),
            PacketId.AddLogicNetworkConnection => AddLogicNetworkConnection.Handle(this, bitStream),
            PacketId.RemoveLogicNetworkConnection => RemoveLogicNetworkConnection.Handle(this, bitStream),
            PacketId.LogicNetworkAlphaNumericChange => LogicNetworkAlphaNumericChange.Handle(this, bitStream),
            PacketId.EndInteractionWithEntity => EndInteractionWithEntity.Handle(this, bitStream),
            PacketId.ActivateJobChallenge => ActivateJobChallenge.Handle(this, bitStream),
            PacketId.TodoListSetTaskTimestamp => TodoListSetTaskTimestamp.Handle(this, bitStream),
            PacketId.MarkChallengeComplete => MarkChallengeComplete.Handle(this, bitStream),
            PacketId.TodoListTaskRemove => TodoListTaskRemove.Handle(this, bitStream),
            PacketId.InventoryArrange => InventoryArrange.Handle(this, bitStream),
            PacketId.InventorySort => InventorySort.Handle(this, bitStream),
            PacketId.InventoryCompact => InventoryCompact.Handle(this, bitStream),
            PacketId.UISettingsSetMiniMapSettings => UISettingsSetMiniMapSettings.Handle(this, bitStream),
            PacketId.SetEmoteBinding => SetEmoteBinding.Handle(this, bitStream),
            PacketId.SetCurrentEmote => SetCurrentEmote.Handle(this, bitStream),
            PacketId.SetPlayerMentalState => SetPlayerMentalState.Handle(this, bitStream),
            PacketId.InventoryItemDrop => InventoryItemDrop.Handle(this, bitStream),
            PacketId.InventoryItemDestroy => InventoryItemDestroy.Handle(this, bitStream),
            PacketId.InventoryItemTransfer => InventoryItemTransfer.Handle(this, bitStream),
            PacketId.InventoryItemTransferToSlot => InventoryItemTransfer.HandleToSlot(this, bitStream),
            PacketId.InventoryItemTransferAll => InventoryItemTransferAll.Handle(this, bitStream),
            PacketId.MailRead => MailRead.Handle(this, bitStream),
            PacketId.MailCheck => MailCheck.Handle(this, bitStream),
            PacketId.DeleteMail => DeleteMail.Handle(this, bitStream),
            PacketId.TakeMailAttachment => TakeMailAttachment.Handle(this, bitStream),
            PacketId.SetMailBoostStatus => SetMailBoostStatus.Handle(this, bitStream),
            PacketId.NPCShopSell => NPCShopSell.Handle(this, bitStream),
            PacketId.RepairItem => RepairItem.Handle(this, bitStream),
            PacketId.StartOpeningMysteryBox => StartOpeningMysteryBox.Handle(this, bitStream),
            PacketId.SetFullBodyAnimationData => SetFullBodyAnimationData.Handle(this, bitStream),
            PacketId.CompleteCollectionMysteryBox => CompleteCollectionMysteryBox.Handle(this, bitStream),
            PacketId.ShopPurchaseWithCurrency => ShopPurchaseWithCurrency.Handle(this, bitStream),
            PacketId.ShopPurchaseWithInventoryItem => ShopPurchaseWithInventoryItem.Handle(this, bitStream),
            PacketId.QueueRecipeOnEntity => QueueRecipeOnEntity.Handle(this, bitStream),
            PacketId.CollectCraftedItemInSlot => CollectCraftedItemInSlot.Handle(this, bitStream),

            PacketId.EntityMoved => EntityMoved.Handle(this, bitStream),
            PacketId.SetInputMovement => SetInputMovement.Handle(this, bitStream),
            PacketId.SetLookAtDirection => SetLookAtDirection.Handle(this, bitStream),
            PacketId.SetPlayerState => SetPlayerState.Handle(this, bitStream),
            PacketId.BuildingGridActivated => BuildingGridActivated.Handle(this),
            PacketId.PlayerDodged => PlayerDodged.Handle(this, bitStream),
            PacketId.PerformJump => PerformJump.Handle(this, bitStream),
            PacketId.EntityLanded => Packets.EntityLanded.Handle(this, bitStream),
            PacketId.TouchedVoxelTrackingSyncUp => Packets.TouchedVoxelTrackingSyncUp.Handle(this, bitStream),
            PacketId.RequestRespawn => Packets.RequestRespawn.Handle(this, bitStream),
            PacketId.JoinDestinationSelectionWorld => JoinDestinationSelectionWorld.Handle(this, bitStream),
            PacketId.JoinHomeWorld => JoinHomeWorld.Handle(this, bitStream),
            PacketId.JoinSocialHub => JoinSocialHub.Handle(this, bitStream),
            PacketId.RequestWorldTeleport => RequestWorldTeleport.Handle(this, bitStream),
            PacketId.RequestCharacterServerTeleport => RequestCharacterServerTeleport.Handle(this, bitStream),
            PacketId.SetIslandPublished => SetIslandPublished.Handle(this, bitStream),
            PacketId.AllowHomeIslandToBeEdited => AllowHomeIslandToBeEdited.Handle(this, bitStream),
            PacketId.InformWorldLiked => InformWorldLiked.Handle(this, bitStream),
            PacketId.RewardTrackStageBuy => RewardTrackStageBuy.Handle(this, bitStream),
            PacketId.RewardTrackStageClaimCompleted => RewardTrackStageClaimCompleted.Handle(this, bitStream),
            PacketId.BuyIslandPromotions => BuyIslandPromotions.Handle(this, bitStream),
            PacketId.BlueprintCreationSetName => BlueprintCreationSetName.Handle(this, bitStream),
            PacketId.BlueprintCreationSetPhotoUUIDs => BlueprintCreationSetPhotoUUIDs.Handle(this, bitStream),
            PacketId.BlueprintCreationSetTags => BlueprintCreationSetTags.Handle(this, bitStream),
            PacketId.BlueprintCreationSetAllowGenericProps => BlueprintCreationSetAllowGenericProps.Handle(this, bitStream),
            PacketId.BlueprintCreationDestroy => BlueprintCreationDestroy.Handle(this, bitStream),
            PacketId.BlueprintCreationSubmit => BlueprintCreationSubmit.Handle(this, bitStream),
            PacketId.BlueprintConstructionConsumeDroppedItems => BlueprintConstructionConsumeDroppedItems.Handle(this, bitStream),
            PacketId.BlueprintConstructionPurchaseRemainingItems => BlueprintConstructionPurchaseRemainingItems.Handle(this, bitStream),
            PacketId.BlueprintConstructionCompleteWithHardCurrency => BlueprintConstructionCompleteWithHardCurrency.Handle(this, bitStream),
            PacketId.BlueprintConstructionComplete => BlueprintConstructionComplete.Handle(this, bitStream),
            PacketId.BlueprintShopPurchaseStudioScroll => BlueprintShopPurchaseStudioScroll.Handle(this, bitStream),
            PacketId.BlueprintShopPurchaseBlueprint => BlueprintShopPurchaseBlueprint.Handle(this, bitStream),
            PacketId.BlueprintShopRevoke => BlueprintShopRevoke.Handle(this, bitStream),
            PacketId.BlueprintRequestSourceData => BlueprintRequestSourceData.Handle(this, bitStream),
            PacketId.BlueprintClaimBlueprintSalesCommission => BlueprintClaimBlueprintSalesCommission.Handle(this, bitStream),
            PacketId.GroupOpenInstanceForMatchmakingNewPlayers => GroupOpenInstanceForMatchmakingNewPlayers.Handle(this),
            PacketId.GameQueueRequest => GameQueueRequest.Handle(this, bitStream),
            PacketId.GameQueueRespondToInvite => GameQueueRespondToInvite.Handle(this, bitStream),
            PacketId.PvPPlayerRequestJoinTeam => PvPPlayerRequestJoinTeam.Handle(this, bitStream),
            PacketId.SetBuildOffScores => SetBuildOffScores.Handle(this, bitStream),
            PacketId.PlayerKickConfirmed => IslandPublishing.KickConfirmed(this),
            PacketId.RequestAdventureStart => RequestAdventureStart.Handle(this, bitStream),
            PacketId.UISettingsSetUISettings => UISettingsSetUISettings.Handle(this, bitStream),
            PacketId.UISettingsSetControlSettings => UISettingsSetControlSettings.Handle(this, bitStream),
            PacketId.UISettingsSetGameplayCameraState => UISettingsSetGameplayCameraState.Handle(this, bitStream),
            PacketId.UISettingsSetHotbarSlotItemSpec => UISettingsSetHotbarSlotItemSpec.Handle(this, bitStream),
            PacketId.UISettingsSelectHotbarSlot => UISettingsSelectHotbarSlot.Handle(this, bitStream),
            PacketId.RunActionList => RunActionListReceived.Handle(this, bitStream),
            PacketId.ProjectileImpacted => ProjectileImpacted.Handle(this, bitStream),
            PacketId.AoETriggered => AoETriggered.Handle(this, bitStream),
            PacketId.AssignCollectionResourcePickup => AssignCollectionResourcePickup.Handle(this, bitStream),
            PacketId.FinalizeCollectionResourcePickup => FinalizeCollectionResourcePickup.Handle(this, bitStream),
            PacketId.EntityPerformedAbility => EntityPerformedAbilityReceived.Handle(this, bitStream),
            PacketId.NotifyPhotoCaptured => NotifyPhotoCaptured.Handle(this, bitStream),
            PacketId.SetPlayerSigil => SetPlayerSigil.Handle(this, bitStream),
            PacketId.AllowFriendToEditHomeIsland => AllowFriendToEditHomeIsland.Handle(this, bitStream),
            PacketId.PhotoDelete => PhotoDelete.Handle(this, bitStream),
            PacketId.EntityStartedSequentialCombo => PlayerActionRelay.Handle(this, bitStream),
            PacketId.SetEntityActionState => PlayerActionRelay.Handle(this, bitStream),
            PacketId.EntityActionRecovery => PlayerActionRelay.Handle(this, bitStream),
            PacketId.SetCharacterCustomisationData => SetCharacterCustomisationData.Handle(this, bitStream),
            PacketId.GroupRequest => GroupRequest.Handle(this, bitStream),
            PacketId.GroupRequestAccept => GroupRequestAccept.Handle(this, bitStream),
            PacketId.GroupRequestReject => GroupRequestReject.Handle(this, bitStream),
            PacketId.GroupLeave => GroupLeave.Handle(this, bitStream),
            PacketId.GroupKickPlayer => GroupKickPlayer.Handle(this, bitStream),
            PacketId.GroupJoinLeader => GroupJoinLeader.Handle(this, bitStream),
            PacketId.GuildCreate => GuildCreate.Handle(this, bitStream),
            PacketId.GuildIncreaseMemberLimit => GuildIncreaseMemberLimit.Handle(this, bitStream),
            PacketId.GuildLeave => GuildLeave.Handle(this, bitStream),
            PacketId.GuildInvite => GuildInvite.Handle(this, bitStream),
            PacketId.GuildRemove => GuildRemove.Handle(this, bitStream),
            PacketId.GuildInvitationResult => GuildInvitationResult.Handle(this, bitStream),
            PacketId.EquipmentMaterialChanged => EquipmentMaterialChanged.Handle(this, bitStream),
            PacketId.SaveCharacterName => SaveCharacterName.Handle(this, bitStream),
            PacketId.RequestEquipInventoryItem => RequestEquipInventoryItem.Handle(this, bitStream),
            PacketId.RequestUnEquipInventoryItem => RequestUnEquipInventoryItem.Handle(this, bitStream),
            PacketId.EnteredGameplay => EnteredGameplay.Handle(this, bitStream),
            PacketId.UnlockPosition or PacketId.QuestContinueChoice => true,
            PacketId.FullScreenVideoCompleted => FullScreenVideoCompleted.Handle(this, bitStream),
            PacketId.RequestStartAnimationSequence => RequestStartAnimationSequenceReceived.Handle(this, bitStream),
            PacketId.AnimationSequenceFadeComplete => RequestStartAnimationSequenceReceived.FadeComplete(this, bitStream),
            PacketId.SetAnimationSequenceProgressData => RequestStartAnimationSequenceReceived.Progress(this, bitStream),
            PacketId.AnimationSequenceCompleted => AnimationSequenceCompletedReceived.Handle(this, bitStream),
            PacketId.NarrativeCompleted => NarrativeCompletedReceived.Handle(this, bitStream),
            PacketId.PlayerAcceptedFriendInvite => PlayerAcceptedFriendInvite.Handle(this, bitStream),
            PacketId.MenuOpened => MenuChanged.Opened(this, bitStream),
            PacketId.MenuClosed => MenuChanged.Closed(this, bitStream),
            PacketId.InputStateChanged => MenuChanged.InputState(this, bitStream),

            PacketId.RequestBuildVolume => RequestBuildVolume.Handle(this, bitStream),

            (PacketId)241 => PerformVoxelActions.Handle(this, bitStream),
            (PacketId)242 => RequestChatChannelData.Handle(this, bitStream),
            _ => false
        };
    }


    public byte[]? CustomisationPayload { get; set; }

    public float LookPitch { get; set; }
    public float LookYaw { get; set; }

    private const uint DepartureTeleportingMethod = 1;
    private const uint DepartureEvent = 0xA4;
    private const int DepartureMilliseconds = 2500;

    private (DateTime Due, Guid CharacterId, WorldInfo Destination, Guid SourceWorldId)? _pendingWorldTravel;

    public bool HasPendingWorldTravel => _pendingWorldTravel.HasValue;

    public bool BeginAnimatedWorldTravel(Guid characterId, WorldInfo destination)
    {
        if (_pendingWorldTravel.HasValue || !PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
            return false;

        aspects.TeleportingMethod = DepartureTeleportingMethod;
        Send(new EntitySync { Id = PlayerEntity.Id, SyncData = PlayerEntity.GetSyncData(newEntity: false, forOwner: true, onlyParameter: "teleportingmethod") });
        Send(new EntityEvent { EventKind = DepartureEvent, EntityId = PlayerEntity.Id });
        _pendingWorldTravel = (DateTime.UtcNow.AddMilliseconds(DepartureMilliseconds), characterId, destination, WorldManager.Info.Id);
        return true;
    }

    private readonly Queue<ISerializablePacket> _sentAfterSync = new();

    public void Tick()
    {
        while (_sentAfterSync.TryDequeue(out var packet))
            Send(packet);

        if (_matchStateDue)
        {
            _matchStateDue = false;
            SendMatchState();
        }

        if (_pendingWorldTravel is { } travel && DateTime.UtcNow >= travel.Due)
        {
            _pendingWorldTravel = null;
            if (IsPlayerInitialized && CharacterId == travel.CharacterId && WorldManager.Info.Id == travel.SourceWorldId)
                WorldTravel.Send(this, travel.CharacterId, travel.Destination);
        }

        if (HasEnteredGameplay && ReturnHomeDueUtc is { } home && DateTime.UtcNow >= home)
            IslandPublishing.KickConfirmed(this);

        JobChallenges.RefreshIfDue(this);
        JobChallengeProgress.CheckFriends(this);
        JobChallengeProgress.CheckPhotoLikes(this);
        JobChallengeProgress.CheckEquipment(this);
        JobChallengeProgress.CheckDeadlines(this);
        ShopPurchases.RefreshIfDue(this);
        FtueScript.Tick(this);

        if (WorldManager.Info.IsStudio)
        {
            BlueprintStudios.Tick(this);
        }
        else if (!WorldManager.Info.HasTemporaryInventory)
        {
            JobChallengeProgress.InventoryChanged(this);
            AdventureQuests.Tick(this);
            ResourceEncounters.InventoryChanged(this);
            BlueprintConstruction.Tick(this);
        }

        if (PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health))
        {
            if (health.IsDead && GameModeTable.SpectateDelay(WorldManager.Info.GameMode) is { } spectateDelay
                && (DateTime.UtcNow - health.DiedUtc).TotalSeconds >= spectateDelay
                && PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
                aspects.IsSpectator = true;

            if (MayRespawn(health))
                RespawnAfterDeath();

            if (IsDown && PlayerEntity.TryGetComponent<ClientCharacterPhysicsComponent>(out var physics))
                physics.InputMovementSpeed = 0;

            if (IsDown != _groupKnowsDead)
            {
                _groupKnowsDead = IsDown;
                Groups.HealthStateChanged(this, _groupKnowsDead);

                if (IsDown)
                    JobChallengeProgress.Died(this);
            }

            Groups.Tick(this);

            health.Regenerate(DateTime.UtcNow, () => Combat.HealthRegeneration(WorldManager, PlayerEntity));
            Perks.CountNearbyPlayers(this);

            if (PlayerEntity.TryGetComponent<BreatheComponent>(out var breathe)
                && PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var bodyTransform))
            {
                var wasDead = health.IsDead;
                var healthBefore = health.SyncedFullHPValues;

                breathe.Update(WorldManager.IsUnderwater(bodyTransform.Position + new Vector3(0, HeadHeight, 0)), health, DateTime.UtcNow);

                if (health.SyncedFullHPValues < healthBefore)
                    BroadcastSelfHit((int)(healthBefore - health.SyncedFullHPValues), HealthComponent.DamageReasonDrowned);

                if (health.IsDead && !wasDead)
                {
                    PlayerConnectionManager.BroadcastToAll(new KillOccurred
                    {
                        SourceEntityId = PlayerEntity.Id,
                        TargetEntityId = PlayerEntity.Id,
                        Kind = DrownedKillKind
                    });

                    Console.WriteLine($"[Breathe] {PlayerEntity.Name}#{PlayerEntity.Id} drowned");
                }
            }

            ApplyVoxelTouch(health, DateTime.UtcNow);
        }

        if (PlayerEntity.TryGetComponent<ClientChargeBarComponent>(out var chargeBar))
            chargeBar.Decay(DateTime.UtcNow);
    }

    public void SendIsLocal()
    {
        Send(new EntitySync
        {
            Id = PlayerEntity.Id,
            SyncData = PlayerEntity.GetSyncData(newEntity: false, forOwner: true, onlyParameter: "islocal")
        });

        Console.WriteLine($"[PlayerConnection] Sent EntitySync(EntityId={PlayerEntity.Id}, islocal=true) to the owner.");
    }

    private bool MayRespawn(ClientHealthComponent health)
        => IsDown && WorldManager.Match?.MayRespawn != false
            && (DateTime.UtcNow - health.DiedUtc).TotalSeconds >= GameModeTable.RespawnDelay(WorldManager.Info.GameMode);

    private void RespawnAfterDeath()
    {
        GameEvents.Record("player.death", WorldManager.Info.Id, CharacterId);
        Respawn();
        _matchStateDue = true;
    }

    private bool _matchStateDue;

    private void SendMatchState()
    {
        if (WorldManager.Match is { } match && WorldManager.EntityManager.TryGetEntity(match.EntityId, out var entity) && entity.TryGetComponent<ClientPvPComponent>(out _))
            Send(new EntitySync { Id = entity.Id, SyncData = entity.GetSyncData(newEntity: false, onlyParameter: nameof(ClientPvPComponent.GameState)) });
    }

    public void RequestRespawn()
    {
        if (PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health) && MayRespawn(health))
            RespawnAfterDeath();
        else
            Console.WriteLine($"[PlayerConnection] {CharacterName} may not respawn yet.");
    }

    private static readonly HashSet<PacketId> ControlPackets =
    [
        PacketId.SetInputMovement,
        PacketId.PerformJump,
        PacketId.RunActionList,
        PacketId.ExecuteEntityAction,
        (PacketId)241,
    ];

    public bool IsDown => PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead
        || PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects) && aspects.IsSpectator;
    private const float HeadHeight = 1.6f;
    private const uint DrownedKillKind = 3;

    private DateTime _nextVoxelTouchUtc;

    public IReadOnlyList<uint> TouchedVoxels { get; set; } = [];

    public void BroadcastSelfHit(int damage, uint reason)
    {
        PlayerConnectionManager.BroadcastToAll(new HitOccurred
        {
            SourceEntityId = PlayerEntity.Id,
            TargetEntityId = PlayerEntity.Id,
            Amount = (uint)damage,
            Kind = reason
        });

        PlayerConnectionManager.BroadcastToAll(new CombatResult
        {
            AttackerEntityId = PlayerEntity.Id,
            VictimEntityId = PlayerEntity.Id,
            Position = PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform) ? transform.Position : Vector3.Zero,
            Damage = (uint)damage
        });
    }

    private void ApplyVoxelTouch(HealthComponent health, DateTime now)
    {
        if (IsDown)
            return;

        var cells = TouchedVoxels.Select(WorldManager.CellOfTouchId).ToList();

        Ai.Crumbles.Touch(PlayerEntity, cells, now);

        if (Ai.Traps.Touch(PlayerEntity, cells, now, now >= _nextVoxelTouchUtc))
        {
            _nextVoxelTouchUtc = now + TouchTraps.SharedCooldown;
            return;
        }

        if (now < _nextVoxelTouchUtc)
            return;

        if (!TouchedVoxels.Any(voxel => WorldManager.GetVoxelByTouchId(voxel) == TouchTraps.MagmaVoxel))
            return;

        _nextVoxelTouchUtc = now + TouchTraps.SharedCooldown;
        health.Damage(TouchTraps.MagmaDamage, HealthComponent.DamageReasonTemperatureHot);

        BroadcastSelfHit(TouchTraps.MagmaDamage, HealthComponent.DamageReasonTemperatureHot);

        if (health.IsDead)
            PlayerConnectionManager.BroadcastToAll(new KillOccurred
            {
                SourceEntityId = PlayerEntity.Id,
                TargetEntityId = PlayerEntity.Id,
                Kind = HealthComponent.DamageReasonTemperatureHot
            });
    }

    public void Respawn()
    {
        if (PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health))
            health.Revive();

        if (PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
            aspects.IsSpectator = false;

        var (position, yawDegrees) = WorldManager.GetRespawnPoint(CharacterId);

        Teleport(position, yawDegrees);
        Ai.PlayerSpawned(PlayerEntity, respawn: true);

        Console.WriteLine($"[PlayerConnection] Respawned player {PlayerEntity.Id} at {position}.");
    }

    public void FallDamage(int damage)
    {
        if (!PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health) || IsDown)
            return;

        health.Damage(damage, HealthComponent.DamageReasonFell);
        BroadcastSelfHit(damage, HealthComponent.DamageReasonFell);

        if (health.IsDead)
            PlayerConnectionManager.BroadcastToAll(new KillOccurred
            {
                SourceEntityId = PlayerEntity.Id,
                TargetEntityId = PlayerEntity.Id,
                Kind = HealthComponent.DamageReasonFell
            });
    }

    public Guid? CharacterId { get; set; }

    public string? CharacterName { get; set; }

    public void Teleport(Vector3 position, float yawDegrees)
    {
        if (PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform))
        {
            transform.Position = position;
            transform.YawDegrees = yawDegrees;
        }

        Send(new PlayerSpawned
        {
            EntityId = PlayerEntity.Id,
            Position = position,
            YawDegrees = yawDegrees
        });
    }

    public void Send(BitStream bitStream)
    {
        _server.Send(bitStream, Guid);
    }

    public void SendAfterSync(ISerializablePacket packet) => _sentAfterSync.Enqueue(packet);

    public void Send(ISerializablePacket packet)
    {
        _server.Send(packet.Serialize(), Guid);
    }

    public void InitialChunkSync()
    {
        WorldManager.SendInitialChunks(this);
    }

    public void InitialEntitiySync()
    {
        WorldManager.SendInitialEntities(this, PlayerEntity, PlayerInitializer);
    }
}