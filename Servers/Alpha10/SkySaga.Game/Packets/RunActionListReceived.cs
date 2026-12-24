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
    private const byte Air = WorldChunk.Air;

    private static readonly (float Input, float Output)[] DigDamageLut = [(-20, 5), (-10, 13), (0, 38), (10, 63), (20, 125), (40, 500)];


    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var actionListId)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var entityId)) return false;
        if (!ReadOptionalUInt32(bitStream, out _)) return false;
        if (!ReadOptionalUInt32(bitStream, out _)) return false;
        if (!ReadPosition(bitStream, out _)) return false;
        if (!ReadDirection(bitStream, out _)) return false;
        if (!bitStream.ReadInt32(SwingPowerMax, out var swingPower)) return false;

        if (!bitStream.ReadInt32(1, out var hasVoxel)) return false;
        if (!bitStream.ReadInt32(0x400, out var voxelX)) return false;
        if (!bitStream.ReadInt32(0xE0, out var voxelY)) return false;
        if (!bitStream.ReadInt32(0x400, out var voxelZ)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var targetEntityId)) return false;
        if (!ReadPosition(bitStream, out var hitPoint)) return false;
        if (!ReadDirection(bitStream, out var hitNormal)) return false;

        var voxel = new Vector3Int(voxelX, voxelY, voxelZ);

        Console.WriteLine($"[RunActionList] list {actionListId} entity {entityId} voxel {(hasVoxel == 1 ? voxel.ToString() : "-")} target {targetEntityId} normal {hitNormal}");

        var usedItem = UsedItem(connection) is { } inHand && !ItemWear.IsBroken(inHand.Entity) ? UsedItem(connection) : null;
        var usedItemCrc = usedItem?.Crc;

        Combat.ActionStarted(connection, actionListId);
        connection.Ai.PlayerActionEnded(connection.PlayerEntity);

        if (ActionListAttackTable.Get(actionListId).Count > 0)
        {
            connection.Ai.Hear(connection.PlayerEntity, "Attack");
            JobChallengeProgress.Simple(connection, "Attack");
        }

        if (ActionListEatTable.TryGet(actionListId, out var eat))
        {
            Eat(connection, eat, usedItem);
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
        var blockId = usedItemCrc is uint crc ? BlockCrcMapping.GetBlockId(crc) : connection.RightHandBlockId;

        if (blockId is int placedBlock)
        {
            var placeAt = new Vector3Int(
                voxel.X + (int)MathF.Round(hitNormal.X),
                voxel.Y + (int)MathF.Round(hitNormal.Y),
                voxel.Z + (int)MathF.Round(hitNormal.Z));

            SetWorldVoxel(connection, placeAt, (byte)placedBlock);

            if (connection.WorldManager.InArea("OldCity_PuzzleBridge", placeAt))
                JobChallengeProgress.Placed(connection, "OldCity_PuzzleBridge");

            connection.Ai.Hear(connection.PlayerEntity, "Build");
            connection.WorldManager.VoxelDamage.TryRemove(placeAt, out _);
            connection.WorldManager.VoxelRegeneration.TryRemove(placeAt, out _);

            if (usedItem is { } placedItem)
                ConsumeOne(connection, placedItem.Entity);

            Console.WriteLine($"[Voxel] placed {placedBlock} at {placeAt}");
            return true;
        }

        var voxelType = GetWorldVoxel(connection, voxel);

        if (!VoxelTable.TryGet(voxelType, out var voxelStats) || !voxelStats.IsDiggable)
            return true;

        connection.Ai.Hear(connection.PlayerEntity, "Dig");

        var (digLevel, powerTier) = usedItemCrc is uint toolCrc && ToolStatTable.TryGet(toolCrc, out var tool)
            ? (tool.DigLevel, tool.MiningPowerTier)
            : (HandDigLevel, HandMiningPowerTier);

        var strength = digLevel * swingPower / (float)SwingPowerMax;

        if (powerTier < voxelStats.MiningToughnessTier)
        {
            Console.WriteLine($"[Voxel] {voxel} type {voxelType} needs mining tier {voxelStats.MiningToughnessTier}, tool has {powerTier}");
            return true;
        }

        var hitDamage = DigDamage(strength - voxelStats.Resistance);
        connection.WorldManager.HitVoxel(voxel, DateTime.UtcNow);

        if (usedItem is { } digger)
            ItemWear.ToolHit(digger.Entity, hitDamage);

        var damage = connection.WorldManager.VoxelDamage.AddOrUpdate(voxel, hitDamage, (_, current) => current + hitDamage);

        if (damage < voxelStats.Durability)
        {
            if (UpdateVoxelDamage.For(connection.WorldManager.Definition, voxel, voxelStats.Durability - damage, connection.PlayerEntity.Id) is { } update)
                connection.PlayerConnectionManager.BroadcastToAll(update);

            Console.WriteLine($"[Voxel] {voxel} type {voxelType} damage {damage}/{voxelStats.Durability} (+{hitDamage})");
            return true;
        }

        if (UpdateVoxelDamage.TryPackVoxelId(connection.WorldManager.Definition, voxel, out var voxelId))
            connection.PlayerConnectionManager.BroadcastToAll(new RemoveVoxelDamage { VoxelId = voxelId });
        connection.WorldManager.VoxelDamage.TryRemove(voxel, out _);
        connection.WorldManager.VoxelRegeneration.TryRemove(voxel, out _);
        SetWorldVoxel(connection, voxel, Air);
        ResourcePickups.SpawnFromVoxel(connection, voxel, voxelType);

        Console.WriteLine($"[Voxel] removed {voxel}");
        return true;
    }

    private static float DigDamage(float input)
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

        var owner = connection.PlayerEntity.TryGetComponent<ClientOwnerComponent>(out var playerOwner) ? playerOwner.Owner : null;
        var materials = item.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];
        var entities = connection.WorldManager.PlaceDevice(UsedCrc(item), device, placeAt, hitNormal, hitPoint, connection.LookYaw, owner, materials);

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

        connection.PlayerConnectionManager.BroadcastToAll(new HealOccurred
        {
            SourceEntityId = connection.PlayerEntity.Id,
            TargetEntityId = connection.PlayerEntity.Id,
            Amount = (uint)healing
        });

        Console.WriteLine($"[Eat] {eat.EatAction} +{healing} HP, now {health.SyncedFullHPValues}/{health.MaxHP}");
    }

    private static void ConsumeOne(PlayerConnection connection, Entity itemEntity)
    {
        if (!itemEntity.TryGetComponent<InventoryItemComponent>(out var item)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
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
        connection.LastUsedItemId = null;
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

    internal static byte GetWorldVoxel(PlayerConnection connection, Vector3Int voxel)
    {
        if (voxel.X < 0 || voxel.Y < 0 || voxel.Z < 0)
            return Air;

        var chunk = new Vector3Int(voxel.X / ChunkSize, voxel.Y / ChunkSize, voxel.Z / ChunkSize);
        var local = new Vector3Int(voxel.X % ChunkSize, voxel.Y % ChunkSize, voxel.Z % ChunkSize);

        return connection.WorldManager.ChunkManager.GetVoxel(chunk, local);
    }

    private static void SetWorldVoxel(PlayerConnection connection, Vector3Int voxel, byte blockType)
    {
        if (voxel.X < 0 || voxel.Y < 0 || voxel.Z < 0)
            return;

        var chunk = new Vector3Int(voxel.X / ChunkSize, voxel.Y / ChunkSize, voxel.Z / ChunkSize);
        var local = new Vector3Int(voxel.X % ChunkSize, voxel.Y % ChunkSize, voxel.Z % ChunkSize);

        connection.WorldManager.ChunkManager.SetVoxel(chunk, local, blockType);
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
