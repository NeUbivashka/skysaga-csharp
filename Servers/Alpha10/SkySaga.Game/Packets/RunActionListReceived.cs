using SkySaga.Game.Database;
using System.Linq;
using System.Numerics;

namespace SkySaga.Game.Packets;

public static class RunActionListReceived
{
    private const int ChunkSize = 32;
    private const float HandDigLevel = 1;
    private const float HandMiningPowerTier = 1;
    private const uint SwingPowerMax = 0x20;
    private const int FoodPerkMaterials = 1;
    private const float LaunchOriginTolerance = 5f;
    private const byte Air = WorldChunk.Air;

    private static readonly (float Input, float Output)[] DigDamageLut = [(-20, 5), (-10, 13), (0, 38), (10, 63), (20, 125), (40, 500)];


    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var actionListId)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!ReadOptionalUInt32(bitStream, out _)) return false;
        if (!ReadOptionalUInt32(bitStream, out _)) return false;
        if (!ReadPosition(bitStream, out var origin)) return false;
        if (!ReadDirection(bitStream, out var aim)) return false;
        if (!bitStream.ReadInt32(SwingPowerMax, out var swingPower)) return false;

        if (!bitStream.ReadInt32(1, out var hasVoxel)) return false;
        if (!bitStream.ReadInt32(0x400, out var voxelX)) return false;
        if (!bitStream.ReadInt32(0xE0, out var voxelY)) return false;
        if (!bitStream.ReadInt32(0x400, out var voxelZ)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var targetEntityId)) return false;
        if (!ReadPosition(bitStream, out var hitPoint)) return false;
        if (!ReadDirection(bitStream, out var hitNormal)) return false;

        var voxel = new Vector3Int(voxelX, voxelY, voxelZ);

        Console.WriteLine($"[RunActionList] list {actionListId} entity {entityId} voxel {(hasVoxel == 1 ? voxel.ToString() : "-")} target {targetEntityId} normal {hitNormal} power {swingPower}");

        if (entityId != connection.PlayerEntity.Id)
        {
            if (connection.Ai.Projectiles.ImpactOf(connection, (int)entityId) is { } impact)
                ProjectileActions(connection, impact, actionListId, hasVoxel == 1 ? voxel : null, (int)targetEntityId, swingPower);
            else
                Console.WriteLine($"[RunActionList] entity {entityId} is neither player {connection.PlayerEntity.Id} nor a projectile of theirs; ignored");

            return true;
        }

        var usedItem = UsedItem(connection) is { } inHand && !ItemWear.IsBroken(inHand.Entity) ? UsedItem(connection) : null;

        if (hasVoxel == 1 && hitNormal == Vector3.Zero && ActionListVoxelActionTable.Has(actionListId, "PlaceVoxelAction"))
            usedItem = BlockInHands(connection);

        var usedItemCrc = usedItem?.Crc;

        Combat.ActionStarted(connection, actionListId);
        connection.Ai.PlayerActionEnded(connection.PlayerEntity);

        if (ActionListAttackTable.Get(actionListId).Count > 0)
        {
            connection.Ai.Hear(connection.PlayerEntity, "Attack");
            JobChallengeProgress.Swung(connection);
        }

        if (ActionListEatTable.TryGet(actionListId, out var eat))
        {
            Eat(connection, eat, usedItem);
            return true;
        }

        if (ActionListLearnTable.TryGet(actionListId, out var learn))
        {
            if (learn == IslandPromoters.Action)
            {
                if (usedItem is { } promoter)
                    IslandPromoters.Use(connection, promoter.Entity);

                return true;
            }

            if (usedItem is { } teacher && TeacherItems.Use(connection, learn, teacher.Entity))
            {
                ConsumeOne(connection, teacher.Entity);
                JobChallengeProgress.Consumed(connection, teacher.Crc);
                connection.SaveState();
            }

            return true;
        }

        if (usedItem is { } inUse && connection.WorldManager.Match?.ItemThrown(connection, actionListId, inUse.Entity.Id, aim) == true)
            return true;

        if (ActionListLaunchTable.TryGet(actionListId, out var launch))
        {
            Launch(connection, launch, usedItem, origin, aim);
            return true;
        }

        if (targetEntityId != 0
            && !(hasVoxel == 1 && connection.WorldManager.IsDugEntity((int)targetEntityId))
            && !(hasVoxel == 1 && PlacesOnDevice(connection, actionListId, usedItemCrc, (int)targetEntityId)))
        {
            Combat.PlayerAttack(connection, actionListId, (int)targetEntityId, usedItemCrc, usedItem?.Entity);
            return true;
        }

        if (hasVoxel != 1)
            return true;

        if (connection.CharacterId is not { } builder || !WorldStore.CanBuild(connection.WorldManager.Info, builder))
        {
            Console.WriteLine($"[Voxel] {connection.CharacterName} may not build in {connection.WorldManager.Info.Kind} {connection.WorldManager.Info.Id}; ignored");
            return true;
        }

        if (usedItem is { } deviceItem
            && DeviceTable.TryGet(deviceItem.Crc, out var device)
            && (ActionListVoxelActionTable.Has(actionListId, "CreateDeviceAction") || ActionListVoxelActionTable.Has(actionListId, "CreateEntityAction")))
        {
            PlaceDevice(connection, deviceItem.Entity, device, voxel, hitNormal, hitPoint);
            connection.Ai.Hear(connection.PlayerEntity, "Build");
            return true;
        }
        var blockId = usedItem is { } block ? BlockCrcMapping.GetBlockId(block.Crc, ResourcePickups.MaterialsOf(block.Entity)) : connection.RightHandBlockId;

        if (blockId is int placedBlock)
        {
            var placeAt = new Vector3Int(
                voxel.X + (int)MathF.Round(hitNormal.X),
                voxel.Y + (int)MathF.Round(hitNormal.Y),
                voxel.Z + (int)MathF.Round(hitNormal.Z));

            if (connection.WorldManager.IsDoorCell(placeAt))
            {
                Console.WriteLine($"[Voxel] {placeAt} belongs to a door; ignored");
                ResendVoxel(connection, placeAt, (byte)placedBlock);
                return true;
            }

            if (!connection.WorldManager.MayEdit(connection.PlayerEntity.Id, placeAt))
            {
                Console.WriteLine($"[Voxel] {placeAt} may not be built on; ignored");
                ResendVoxel(connection, placeAt, (byte)placedBlock);
                return true;
            }

            if (GetWorldVoxel(connection, placeAt) is not (Air or WorldManager.WaterVoxel))
            {
                ResendVoxel(connection, placeAt, (byte)placedBlock);
                return true;
            }

            SetWorldVoxel(connection.WorldManager, placeAt, (byte)placedBlock);

            if (connection.WorldManager.EditableEntityAt(placeAt) is { } entityName)
                JobChallengeProgress.Placed(connection, entityName);

            connection.Ai.Hear(connection.PlayerEntity, "Build");
            connection.WorldManager.VoxelDamage.TryRemove(placeAt, out _);
            connection.WorldManager.VoxelRegeneration.TryRemove(placeAt, out _);

            if (usedItem is { } placedItem)
            {
                var placedMaterials = ResourcePickups.MaterialsOf(placedItem.Entity);
                ConsumeOne(connection, placedItem.Entity);
                JobChallengeProgress.PlacedItem(connection, placedItem.Crc, placedMaterials);
            }

            Console.WriteLine($"[Voxel] placed {placedBlock} at {placeAt}");
            return true;
        }

        if (!ActionListVoxelActionTable.Has(actionListId, "DigAction"))
            return true;

        var (digLevel, powerTier) = usedItemCrc is uint toolCrc && ToolStatTable.TryGet(toolCrc, out var tool)
            ? (tool.DigLevel, tool.MiningPowerTier)
            : (HandDigLevel, HandMiningPowerTier);

        DigVoxel(connection, voxel, digLevel * swingPower / SwingPowerMax, powerTier, usedItem?.Entity, true);
        return true;
    }

    private static void ProjectileActions(PlayerConnection connection, Projectiles.PlayerImpact impact, uint actionListId, Vector3Int? voxel, int targetEntityId, int power)
    {
        var strikes = targetEntityId != 0 && !(voxel is not null && connection.WorldManager.IsDugEntity(targetEntityId));

        if (strikes)
        {
            if (ActionListAttackTable.Get(actionListId).Count > 0 && impact.Take(targetEntityId, null))
                Combat.PlayerProjectileHit(connection, actionListId, targetEntityId, impact);

            return;
        }

        if (voxel is not { } block
            || !ActionListVoxelActionTable.Has(actionListId, "DigAction")
            || connection.CharacterId is not { } builder
            || !WorldStore.CanBuild(connection.WorldManager.Info, builder)
            || !impact.Take(0, block))
            return;

        DigVoxel(connection, block, impact.Launch.ImpactDigLevel * power / SwingPowerMax, impact.Launch.ImpactMiningPowerTier, null, false);
    }

    private static void DigVoxel(PlayerConnection connection, Vector3Int voxel, float strength, float powerTier, Entity? digger, bool collect)
    {
        var voxelType = GetWorldVoxel(connection, voxel);

        if (!VoxelTable.TryGet(voxelType, out var voxelStats) || !voxelStats.IsDiggable || !connection.WorldManager.MayEdit(connection.PlayerEntity.Id, voxel))
            return;

        connection.Ai.Hear(connection.PlayerEntity, "Dig");

        if (powerTier < voxelStats.MiningToughnessTier)
        {
            Console.WriteLine($"[Voxel] {voxel} type {voxelType} needs mining tier {voxelStats.MiningToughnessTier}, tool has {powerTier}");
            return;
        }

        var hitDamage = DigDamage(strength - voxelStats.Resistance);

        if (digger is not null)
            ItemWear.ToolHit(digger, 1);

        if (DamageVoxel(connection.WorldManager, connection.PlayerConnectionManager, connection.PlayerEntity.Id, voxel, voxelType, voxelStats.Durability, hitDamage))
        {
            ResourcePickups.SpawnFromVoxel(connection, voxel, voxelType, collect);
            JobChallengeProgress.Dug(connection, digger is null ? null : UsedCrc(digger));
        }
    }

    internal static void BlastVoxel(IWorldManager world, PlayerConnectionManager connections, int sourceId, Vector3Int voxel, float strength, float powerTier)
    {
        if (world.Info.IsCopy || !world.MayEdit(sourceId, voxel))
            return;

        var voxelType = GetWorldVoxel(world, voxel);

        if (!VoxelTable.TryGet(voxelType, out var voxelStats) || !voxelStats.IsDiggable || powerTier < voxelStats.MiningToughnessTier)
            return;

        if (DamageVoxel(world, connections, sourceId, voxel, voxelType, voxelStats.Durability, DigDamage(strength - voxelStats.Resistance)))
            ResourcePickups.ClearVoxel(world, connections, voxel, voxelType);
    }

    private static bool DamageVoxel(IWorldManager world, PlayerConnectionManager connections, int sourceId, Vector3Int voxel, byte voxelType, float durability, float hitDamage)
    {
        world.HitVoxel(voxel, DateTime.UtcNow);

        var damage = world.VoxelDamage.AddOrUpdate(voxel, hitDamage, (_, current) => current + hitDamage);

        if (damage < durability)
        {
            if (UpdateVoxelDamage.For(world.Definition, voxel, durability - damage, sourceId) is { } update)
                connections.BroadcastToAll(update);

            Console.WriteLine($"[Voxel] {voxel} type {voxelType} damage {damage}/{durability} (+{hitDamage})");
            return false;
        }

        if (UpdateVoxelDamage.TryPackVoxelId(world.Definition, voxel, out var voxelId))
            connections.BroadcastToAll(new RemoveVoxelDamage { VoxelId = voxelId });
        world.VoxelDamage.TryRemove(voxel, out _);
        world.VoxelRegeneration.TryRemove(voxel, out _);
        SetWorldVoxel(world, voxel, Air);

        Console.WriteLine($"[Voxel] removed {voxel}");
        return true;
    }

    internal static float DigDamage(float input)
    {
        if (input <= DigDamageLut[0].Input)
            return DigDamageLut[0].Output;

        for (var i = 1; i < DigDamageLut.Length; i++)
        {
            var (x1, y1) = DigDamageLut[i];

            if (input <= x1)
            {
                var (x0, y0) = DigDamageLut[i - 1];
                return y0 + (y1 - y0) * (input - x0) / (x1 - x0);
            }
        }

        return DigDamageLut[^1].Output;
    }

    private static bool PlacesOnDevice(PlayerConnection connection, uint actionListId, uint? usedItemCrc, int targetEntityId)
        => usedItemCrc is { } crc
            && DeviceTable.TryGet(crc, out _)
            && ActionListAttackTable.Get(actionListId).Count == 0
            && (ActionListVoxelActionTable.Has(actionListId, "CreateDeviceAction") || ActionListVoxelActionTable.Has(actionListId, "CreateEntityAction"))
            && connection.WorldManager.EntityManager.TryGetEntity(targetEntityId, out var target)
            && DeviceTable.TryGetByEntity(target.Name, out _);

    private static void PlaceDevice(PlayerConnection connection, Entity item, DeviceInfo device, Vector3Int voxel, Vector3 hitNormal, Vector3 hitPoint)
    {
        var placeAt = new Vector3Int(
            voxel.X + (int)MathF.Round(hitNormal.X),
            voxel.Y + (int)MathF.Round(hitNormal.Y),
            voxel.Z + (int)MathF.Round(hitNormal.Z));

        if (!connection.WorldManager.MayEdit(connection.PlayerEntity.Id, placeAt))
        {
            Console.WriteLine($"[Device] {device.Entity} not placed at {placeAt}: may not be built on");
            return;
        }

        var owner = connection.PlayerEntity.TryGetComponent<ClientOwnerComponent>(out var playerOwner) ? playerOwner.Owner : null;
        var materials = item.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];
        var entities = connection.WorldManager.PlaceDevice(UsedCrc(item), device, placeAt, hitNormal, hitPoint, connection.LookYaw, owner, materials, IslandPromoters.IslandOf(item));

        if (entities.Count == 0)
        {
            Console.WriteLine($"[Device] {device.Entity} not placed at {placeAt}: the space is taken or the entity is unknown");
            return;
        }

        foreach (var entity in entities)
            connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true)
            });

        JobChallengeProgress.PlacedItem(connection, UsedCrc(item), materials);
        ConsumeOne(connection, item);

        var transform = entities[^1].TryGetComponent<TransformComponent>(out var placedTransform) ? placedTransform : null;
        Console.WriteLine($"[Device] placed {device.Entity} ({entities[^1].Id}) at {placeAt}, hit {hitPoint}, look {connection.LookYaw:F0}, yaw {transform?.YawDegrees:F0}, position {transform?.Position}");
    }

    private static uint UsedCrc(Entity item)
        => item.TryGetComponent<InventoryItemComponent>(out var component) && component.InventorySlotData.Name is uint crc ? crc : 0;

    private static void Eat(PlayerConnection connection, ListEat eat, (Entity Entity, uint Crc)? usedItem)
    {
        if (usedItem is not { } food
            || !connection.PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health)
            || health.IsDead)
            return;

        var healing = (int)MathF.Round(eat.HealthBoost * PerkTable.FoodHealthMultiplier(ResourcePickups.MaterialsOf(food.Entity).Take(FoodPerkMaterials)));

        health.Heal(healing);
        ConsumeOne(connection, food.Entity);
        JobChallengeProgress.Consumed(connection, food.Crc);

        connection.PlayerConnectionManager.BroadcastToAll(new HealOccurred
        {
            SourceEntityId = connection.PlayerEntity.Id,
            TargetEntityId = connection.PlayerEntity.Id,
            Amount = (uint)healing
        });

        Console.WriteLine($"[Eat] {eat.EatAction} +{healing} HP, now {health.SyncedFullHPValues}/{health.MaxHP}");
    }

    private static void Launch(PlayerConnection connection, ListLaunch launch, (Entity Entity, uint Crc)? usedItem, Vector3 origin, Vector3 aim)
    {
        if (usedItem is not { } launcher
            || !launch.Launchers.Contains(launcher.Crc)
            || !CreatureAiTable.TryGetProjectile(launch.EquippedAction, out var projectile)
            || Combat.PositionOf(connection.PlayerEntity) is not Vector3 position
            || Vector3.Distance(position, origin) > LaunchOriginTolerance)
        {
            Console.WriteLine($"[Projectiles] player {connection.PlayerEntity.Id} may not run {launch.EquippedAction} from {origin}");
            return;
        }

        var thrown = launcher.Crc == launch.Resource ? launcher.Entity : FindItem(connection, launch.Resource);

        if (thrown is null)
        {
            Console.WriteLine($"[Projectiles] player {connection.PlayerEntity.Id} has no {ItemTable.NameOf(ItemTable.IndexOf(launch.Resource))} for {launch.EquippedAction}");
            return;
        }

        if (connection.Ai.Projectiles.LaunchFromPlayer(connection, origin, aim, projectile, launch.Resource, thrown, launcher.Crc, launcher.Entity))
        {
            JobChallengeProgress.Launched(connection, launch.Resource);

            if (launch.ConsumesResource)
                ConsumeOne(connection, thrown);
        }
    }

    private static Entity? FindItem(PlayerConnection connection, uint crc)
        => connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            ? inventory.InventoryEntityList
                .Select(id => id != 0 && connection.WorldManager.EntityManager.TryGetEntity(id, out var item) ? item : null)
                .FirstOrDefault(item => item is not null && UsedCrc(item) == crc)
            : null;

    private static void ConsumeOne(PlayerConnection connection, Entity itemEntity)
    {
        if (!itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || item.InventorySlotData.IsUnlimited)
            return;

        if (item.InventorySlotData.Count > 1)
        {
            item.InventorySlotData = item.InventorySlotData.WithCount(item.InventorySlotData.Count - 1);
            return;
        }

        var slot = inventory.InventoryEntityList.IndexOf(itemEntity.Id);

        if (slot >= 0)
        {
            List<int> list = [.. inventory.InventoryEntityList];
            list[slot] = 0;
            inventory.InventoryEntityList = list;
        }

        connection.WorldManager.EntityManager.RemoveEntity(itemEntity.Id);
        connection.PlayerConnectionManager.BroadcastRemovedAfterSync(itemEntity.Id);

        if (connection.LastUsedItemId == itemEntity.Id || connection.LastUsedItemId == slot)
            connection.LastUsedItemId = null;
    }

    private static (Entity Entity, uint Crc)? BlockInHands(PlayerConnection connection)
    {
        foreach (var hand in new[] { ClientEquippedItemComponent.Slot.LeftHand, ClientEquippedItemComponent.Slot.RightHand })
            if (ItemIdentity.Held(connection, (int)hand) is { } held
                && held.TryGetComponent<InventoryItemComponent>(out var item)
                && item.InventorySlotData.Name is uint crc
                && BlockCrcMapping.GetBlockId(crc, ResourcePickups.MaterialsOf(held)) is not null)
                return (held, crc);

        return null;
    }

    private static (Entity Entity, uint Crc)? UsedItem(PlayerConnection connection)
    {
        if (connection.LastUsedItemId is not int usedId
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return null;

        var entityId = inventory.InventoryEntityList.Contains(usedId)
            ? usedId
            : usedId >= 0 && usedId < inventory.InventoryEntityList.Count ? inventory.InventoryEntityList[usedId] : 0;

        if (entityId == 0
            || !connection.WorldManager.EntityManager.TryGetEntity(entityId, out var itemEntity)
            || !itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
            || item.InventorySlotData.Name is not uint crc)
            return null;

        Console.WriteLine($"[RunActionList] used item {usedId} = {ItemTable.NameOf(ItemTable.IndexOf(crc))}");
        return (itemEntity, crc);
    }

    internal static byte GetWorldVoxel(PlayerConnection connection, Vector3Int voxel) => GetWorldVoxel(connection.WorldManager, voxel);

    internal static byte GetWorldVoxel(IWorldManager world, Vector3Int voxel)
    {
        if (voxel.X < 0 || voxel.Y < 0 || voxel.Z < 0)
            return Air;

        var chunk = new Vector3Int(voxel.X / ChunkSize, voxel.Y / ChunkSize, voxel.Z / ChunkSize);
        var local = new Vector3Int(voxel.X % ChunkSize, voxel.Y % ChunkSize, voxel.Z % ChunkSize);

        return world.ChunkManager.GetVoxel(chunk, local);
    }

    private static void ResendVoxel(PlayerConnection connection, Vector3Int voxel, byte predicted)
    {
        var chunk = new Vector3Int(voxel.X / ChunkSize, voxel.Y / ChunkSize, voxel.Z / ChunkSize);
        var local = new Vector3Int(voxel.X % ChunkSize, voxel.Y % ChunkSize, voxel.Z % ChunkSize);

        connection.Send(MapChunkManager.GetPartialChunkEditSync(chunk, local, predicted, connection.WorldManager.ChunkManager.GetVoxel(voxel)));
    }

    private static void SetWorldVoxel(IWorldManager world, Vector3Int voxel, byte blockType)
    {
        if (voxel.X < 0 || voxel.Y < 0 || voxel.Z < 0)
            return;

        var chunk = new Vector3Int(voxel.X / ChunkSize, voxel.Y / ChunkSize, voxel.Z / ChunkSize);
        var local = new Vector3Int(voxel.X % ChunkSize, voxel.Y % ChunkSize, voxel.Z % ChunkSize);

        world.ChunkManager.SetVoxel(chunk, local, blockType);
        world.EditableVoxelChanged(voxel);
    }

    internal static bool ReadOptionalUInt32(BitStream bitStream, out uint? value)
    {
        value = null;

        if (!bitStream.ReadInt32(1, out var present)) return false;
        if (present == 0) return true;
        if (!bitStream.ReadFullWidthUInt32(out var raw)) return false;

        value = raw;
        return true;
    }

    internal static bool ReadPosition(BitStream bitStream, out Vector3 position)
    {
        position = default;

        if (!bitStream.ReadInt32(0x10000, out var x)) return false;
        if (!bitStream.ReadInt32(0x7F80, out var y)) return false;
        if (!bitStream.ReadInt32(0x10000, out var z)) return false;

        position = new Vector3(x / 64f, (y - 0x3FC0) / 64f, z / 64f);
        return true;
    }

    internal static bool ReadDirection(BitStream bitStream, out Vector3 direction)
    {
        direction = default;

        if (!bitStream.ReadInt32(0x80, out var x)) return false;
        if (!bitStream.ReadInt32(0x80, out var y)) return false;
        if (!bitStream.ReadInt32(0x80, out var z)) return false;

        direction = new Vector3((x - 0x40) / 64f, (y - 0x40) / 64f, (z - 0x40) / 64f);
        return true;
    }
}
